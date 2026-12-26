using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace TutorStudy
{
    // Bounded runtime measurement sampling. Samples are aggregated only; no
    // unbounded sample list is retained or exported.
    public static class RuntimeMeasurements
    {
        public const int MaxConfigs = 16;
        private static readonly string[] Builtin = {
            "displacement", "speed", "velocity", "peakHeight", "jumpHeight",
            "grounding", "groundedTransitions", "landingTime", "rotation"
        };
        private static readonly Dictionary<string, Func<GameObject, Config, IAdapter>> Custom =
            new Dictionary<string, Func<GameObject, Config, IAdapter>>(StringComparer.OrdinalIgnoreCase);

        [Serializable] public class Config
        {
            public string kind, target, adapter, component;
            public string timeDomain = "scaled";
            public string timeOrigin = "jump";
            public string dimension = "total";
            public int phase;
            public Vector3 up = Vector3.up;
        }
        [Serializable] public class Result
        {
            public string kind, target, unit, detail, error;
            public bool valid;
            public float minimum, maximum, average, first, last;
            public float landingTime, airTime, takeoffTime;
            public int transitions;
            public Vector3 vector;
            public string phase, timeDomain, timeOrigin, dimension, status, reason, landingStatus;
            public int sampleCount, frameCount;
            public float requestedDuration, actualDuration, simulatedDuration, realDuration;
            public float minimumInterval, maximumInterval, averageInterval, firstTimestamp, lastTimestamp;
            public bool wasAirborne, landed, neverAirborne;
            public float cumulativeRotation, netRotation;
            public float speedHorizontalMaximum, speedVerticalMaximum, speedTotalMaximum;
            public Vector3 peakVelocity;
        }
        [Serializable] public struct Clock
        {
            public float scaled, unscaled, fixedTime, real;
            public int frame;
            public static Clock All(float t, int frame = 0) => new Clock {scaled = t, unscaled = t, fixedTime = t, real = t, frame = frame};
        }
        public interface IAdapter
        {
            void Start(GameObject target, Config config);
            void Sample(float time, float deltaTime);
            void Finish();
            Result Result {get;}
        }
        public interface ITimedAdapter : IAdapter
        {
            void Start(GameObject target, Config config, float startTime);
            void Finish(float endTime);
        }

        public static void RegisterAdapter(string name, Func<GameObject, Config, IAdapter> factory)
        {
            if(string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Adapter name is required");
            if(factory == null) throw new ArgumentNullException(nameof(factory));
            Custom[name.Trim()] = factory;
        }
        public static bool UnregisterAdapter(string name) =>
            !string.IsNullOrWhiteSpace(name) && Custom.Remove(name.Trim());
        public static bool IsBuiltin(string kind) =>
            !string.IsNullOrWhiteSpace(kind) && Builtin.Any(b => string.Equals(b, kind.Trim(), StringComparison.OrdinalIgnoreCase));
        public static bool HasAdapter(string name) =>
            !string.IsNullOrWhiteSpace(name) && (Custom.ContainsKey(name.Trim()) || IsBuiltin(name));
        private static string NormalizeDomain(string domain)
        {
            string d = (domain ?? "").Trim().ToLowerInvariant();
            if(d == "" || d == "scaled" || d == "simulation") return "scaled";
            if(d == "unscaled" || d == "realtime" || d == "real") return "real";
            if(d == "fixed" || d == "fixedtime") return "fixed";
            throw new ArgumentException("Unknown measurement timeDomain: " + domain);
        }
        private static string NormalizeOrigin(string origin)
        {
            string o = (origin ?? "").Trim().ToLowerInvariant();
            if(o == "" || o == "jump") return "jump";
            if(o == "sequence") return "sequence";
            if(o == "phase") return "phase";
            throw new ArgumentException("Unknown measurement timeOrigin: " + origin);
        }
        private static string NormalizeDimension(string dimension)
        {
            string d = (dimension ?? "").Trim().ToLowerInvariant();
            if(d == "" || d == "total" || d == "magnitude") return "total";
            if(d == "horizontal") return "horizontal";
            if(d == "vertical") return "vertical";
            throw new ArgumentException("Unknown measurement dimension: " + dimension);
        }
        public static void Validate(Config[] configs)
        {
            if(configs == null) return;
            if(configs.Length < 1 || configs.Length > MaxConfigs)
                throw new ArgumentException("Expected 1-16 runtime measurements");
            foreach(var c in configs)
            {
                if(c == null) throw new ArgumentException("Measurement config is required");
                string adapter = (c.adapter ?? "").Trim();
                string kind = (c.kind ?? "").Trim();
                if(adapter.Length > 0)
                {
                    if(!Custom.ContainsKey(adapter))
                        throw new ArgumentException("Unknown measurement adapter: " + adapter);
                }
                else if(kind.Length == 0 || (!IsBuiltin(kind) && !Custom.ContainsKey(kind)))
                    throw new ArgumentException("Unknown measurement kind: " + c.kind);
                NormalizeDomain(c.timeDomain);
                NormalizeOrigin(c.timeOrigin);
                NormalizeDimension(c.dimension);
                if(c.phase < 0 || c.phase > 100) throw new ArgumentException("Measurement phase must be between 0 and 100");
                if(!Finite(c.up.x) || !Finite(c.up.y) || !Finite(c.up.z))
                    throw new ArgumentException("Measurement up vector must be finite");
            }
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static Vector3 Up(Config c) => c != null && c.up.sqrMagnitude > 1e-12f ? c.up.normalized : Vector3.up;
        private static bool IsGrounded(GameObject target, string component)
        {
            if(target == null) return false;
            if(!string.IsNullOrWhiteSpace(component))
            {
                var ccNamed = target.GetComponents<Component>().FirstOrDefault(x => x != null &&
                    (string.Equals(x.GetType().Name, component, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(x.GetType().FullName, component, StringComparison.OrdinalIgnoreCase)));
                if(ccNamed is CharacterController ccNamedController) return ccNamedController.isGrounded;
                if(ccNamed is Collider cNamed) return cNamed.enabled && GroundedByRay(target, cNamed);
            }
            var cc = target.GetComponent<CharacterController>();
            if(cc != null) return cc.enabled && cc.isGrounded;
            var collider = target.GetComponent<Collider>();
            if(collider != null) return collider.enabled && GroundedByRay(target, collider);
            var body = target.GetComponent<Rigidbody>();
            if(body != null) return body.linearVelocity.y <= .05f && GroundedByRay(target, null);
            return false;
        }
        private static bool GroundedByRay(GameObject target, Collider collider)
        {
            float distance = .15f;
            Vector3 origin = target.transform.position;
            if(collider != null)
            {
                var bounds = collider.bounds;
                origin = bounds.center;
                distance = bounds.extents.y + .12f;
            }
            return Physics.Raycast(origin, Vector3.down, distance, ~0, QueryTriggerInteraction.Ignore);
        }
        private static IAdapter Create(Config c, GameObject target)
        {
            string adapter = (c.adapter ?? "").Trim();
            string kind = (c.kind ?? "").Trim();
            if(adapter.Length > 0 && Custom.TryGetValue(adapter, out var factory)) return factory(target, c);
            if(kind.Length > 0 && Custom.TryGetValue(kind, out factory)) return factory(target, c);
            switch(kind.ToLowerInvariant())
            {
                case "displacement": return new DisplacementAdapter();
                case "speed": return new SpeedAdapter();
                case "velocity": return new VelocityAdapter();
                case "peakheight":
                case "jumpheight": return new HeightAdapter();
                case "grounding":
                case "groundedtransitions": return new GroundingAdapter();
                case "landingtime": return new LandingTimeAdapter();
                case "rotation": return new RotationAdapter();
                default: throw new ArgumentException("Unknown measurement kind: " + kind);
            }
        }
        private abstract class TimedAdapter : ITimedAdapter
        {
            protected GameObject target;
            protected Config config;
            protected float startTime, elapsed;
            protected Result result = new Result();
            public Result Result => result;
            public void Start(GameObject target, Config config) => Start(target, config, 0f);
            public void Finish() => Finish(0f);
            public abstract void Start(GameObject target, Config config, float startTime);
            public abstract void Sample(float time, float deltaTime);
            public abstract void Finish(float endTime);
            protected void Begin(GameObject target, Config config, float startTime)
            {
                this.target = target; this.config = config; this.startTime = startTime;
                result = new Result {kind = config.kind, target = target != null ? target.name : config.target,
                    unit = "", valid = target != null, detail = target != null ? "" : "Target was not found"};
                if(target == null) {result.valid = false; result.error = "Target was not found"; result.reason = result.error;}
            }
        }
        private sealed class DisplacementAdapter : TimedAdapter
        {
            private Vector3 start;
            private float max;
            public override void Start(GameObject go, Config c, float t)
            {
                Begin(go, c, t);
                if(go == null) return;
                start = go.transform.position; result.unit = "m"; result.kind = c.kind;
            }
            public override void Sample(float time, float dt)
            {
                if(target == null) return;
                Vector3 delta = target.transform.position - start;
                float distance = delta.magnitude;
                max = Mathf.Max(max, distance);
                result.vector = delta;
                result.minimum = Mathf.Min(result.minimum, distance);
                result.maximum = max; result.first = 0f; result.last = distance;
                result.average = time > startTime ? distance / (time - startTime) : result.average;
                result.detail = "Max displacement " + max.ToString("F3", CultureInfo.InvariantCulture) + " m";
                elapsed = time - startTime;
            }
            public override void Finish(float endTime) { result.last = target != null ? (target.transform.position - start).magnitude : result.last;
                result.vector = target != null ? target.transform.position - start : result.vector; }
        }
        private class SpeedAdapter : TimedAdapter
        {
            protected Vector3 lastPosition;
            protected float elapsedSamples, sumSpeed, sumSelected, maxSpeed, maxHorizontal, maxVertical, maxTotal;
            protected float minSelected = float.MaxValue;
            protected int samples;
            protected Vector3 lastVelocity, peakVelocity;
            protected bool initialized;
            public override void Start(GameObject go, Config c, float t)
            {
                Begin(go, c, t);
                if(go == null) return;
                lastPosition = go.transform.position; result.unit = "m/s"; result.kind = c.kind;
                result.minimum = 0f;
            }
            public override void Sample(float time, float dt)
            {
                if(target == null || dt <= 1e-6f) return;
                Vector3 position = target.transform.position;
                Vector3 velocity = (position - lastPosition) / dt;
                lastPosition = position;
                Vector3 up = Up(config);
                float vertical = Mathf.Abs(Vector3.Dot(velocity, up));
                float total = velocity.magnitude;
                float horizontal = (velocity - Vector3.Project(velocity, up)).magnitude;
                samples++;
                sumSpeed += total; elapsedSamples += dt;
                if(total > maxTotal) {maxTotal = total; peakVelocity = velocity;}
                if(horizontal > maxHorizontal) maxHorizontal = horizontal;
                if(vertical > maxVertical) maxVertical = vertical;
                lastVelocity = velocity;
                result.speedHorizontalMaximum = maxHorizontal;
                result.speedVerticalMaximum = maxVertical;
                result.speedTotalMaximum = maxTotal;
                result.peakVelocity = peakVelocity;
                result.vector = lastVelocity;
                string dimension = NormalizeDimension(config.dimension);
                float currentSample = dimension == "horizontal" ? horizontal : dimension == "vertical" ? vertical : total;
                float selected = dimension == "horizontal" ? maxHorizontal : dimension == "vertical" ? maxVertical : maxTotal;
                sumSelected += currentSample;
                minSelected = Mathf.Min(minSelected, currentSample);
                result.dimension = dimension;
                result.maximum = selected;
                result.minimum = minSelected;
                result.average = samples > 0 ? sumSelected / samples : 0f;
                if(samples == 1) result.first = currentSample;
                result.last = currentSample;
                result.detail = dimension + " peak speed " + selected.ToString("F3", CultureInfo.InvariantCulture) + " m/s";
                elapsed = time - startTime;
            }
            public override void Finish(float endTime)
            {
                result.speedHorizontalMaximum = maxHorizontal;
                result.speedVerticalMaximum = maxVertical;
                result.speedTotalMaximum = maxTotal;
                result.peakVelocity = peakVelocity;
                result.vector = lastVelocity;
                result.maximum = NormalizeDimension(config?.dimension) == "horizontal" ? maxHorizontal :
                    NormalizeDimension(config?.dimension) == "vertical" ? maxVertical : maxTotal;
            }
        }
        private sealed class VelocityAdapter : SpeedAdapter
        {
            public override void Start(GameObject go, Config c, float t)
            {
                base.Start(go, c, t);
                if(result != null) {result.unit = "m/s"; result.kind = c.kind;}
            }
            public override void Sample(float time, float dt)
            {
                base.Sample(time, dt);
                result.detail = NormalizeDimension(config.dimension) + " peak velocity " +
                    result.maximum.ToString("F3", CultureInfo.InvariantCulture) + " m/s";
            }
        }
        private abstract class GroundAwareAdapter : TimedAdapter
        {
            protected bool lastGrounded, haveGrounded, wasAirborne, landed;
            protected float takeoffAbs, landingAbs;
            protected int transitionCount;
            protected void SampleGround(float time)
            {
                bool grounded = IsGrounded(target, config.component);
                if(!haveGrounded)
                {
                    haveGrounded = true; lastGrounded = grounded;
                    result.wasAirborne = !grounded; result.landed = grounded;
                    result.neverAirborne = grounded;
                    if(!grounded) {wasAirborne = true; takeoffAbs = time;}
                }
                else if(grounded != lastGrounded)
                {
                    transitionCount++;
                    if(!grounded)
                    {
                        if(!wasAirborne) takeoffAbs = time;
                        wasAirborne = true;
                    }
                    else if(wasAirborne && !landed)
                    {
                        landed = true; landingAbs = time;
                    }
                    lastGrounded = grounded;
                }
                result.transitions = transitionCount;
                result.wasAirborne = wasAirborne;
                result.landed = landed;
                result.neverAirborne = !wasAirborne;
                if(landed && wasAirborne)
                {
                    result.airTime = Mathf.Max(0, landingAbs - takeoffAbs);
                    string origin = NormalizeOrigin(config.timeOrigin);
                    result.timeOrigin = origin;
                    float originTime = origin == "sequence" || origin == "phase" ? startTime : takeoffAbs;
                    result.takeoffTime = origin == "jump" ? 0f : Mathf.Max(0, takeoffAbs - originTime);
                    result.landingTime = origin == "jump" ? result.airTime : Mathf.Max(0, landingAbs - originTime);
                    result.maximum = result.landingTime;
                    result.last = result.airTime;
                    result.landingStatus = "landed";
                }
                else if(!wasAirborne)
                {
                    result.landingStatus = "neverAirborne";
                    result.maximum = 0f; result.last = 0f; result.landingTime = 0f;
                }
                else if(!landed)
                {
                    result.landingStatus = "notLanded";
                    result.landingTime = 0f;
                }
            }
            protected void FinishGround(bool landingRequired)
            {
                result.transitions = transitionCount;
                if(landingRequired && !landed)
                {
                    result.valid = false;
                    result.status = wasAirborne ? "notLanded" : "neverAirborne";
                    result.reason = wasAirborne ? "Landing was not observed before measurement ended." : "No takeoff was observed.";
                    result.error = result.reason;
                    result.detail = result.reason;
                }
                else if(landed)
                {
                    result.valid = true; result.status = "landed";
                }
                else
                {
                    result.valid = true; result.status = "neverAirborne";
                }
            }
        }
        private sealed class HeightAdapter : GroundAwareAdapter
        {
            private Vector3 startPosition;
            private float maxHeight;
            public override void Start(GameObject go, Config c, float t)
            {
                Begin(go, c, t);
                if(go == null) return;
                startPosition = go.transform.position; result.unit = "m"; result.kind = c.kind;
                lastGrounded = IsGrounded(go, c.component); haveGrounded = true;
                result.neverAirborne = lastGrounded; result.landed = lastGrounded;
                if(!lastGrounded) {wasAirborne = true; takeoffAbs = t;}
            }
            public override void Sample(float time, float dt)
            {
                if(target == null) return;
                Vector3 up = Up(config);
                float height = Vector3.Dot(target.transform.position - startPosition, up);
                maxHeight = Mathf.Max(maxHeight, height);
                result.minimum = Mathf.Min(result.minimum, height);
                result.maximum = maxHeight; result.first = 0f; result.last = height;
                result.average = (time > startTime) ? maxHeight / (time - startTime) : result.average;
                result.detail = "Peak height " + maxHeight.ToString("F3", CultureInfo.InvariantCulture) + " m";
                elapsed = time - startTime;
                SampleGround(time);
            }
            public override void Finish(float endTime)
            {
                result.maximum = maxHeight;
                FinishGround(false);
                if(!result.valid) result.valid = true; // height remains a valid measurement even without a landing
            }
        }
        private sealed class GroundingAdapter : GroundAwareAdapter
        {
            private int sampleCount;
            public override void Start(GameObject go, Config c, float t)
            {
                Begin(go, c, t);
                if(go == null) return;
                result.unit = "transitions"; result.kind = c.kind;
                lastGrounded = IsGrounded(go, c.component); haveGrounded = true;
                result.neverAirborne = lastGrounded; result.landed = lastGrounded;
                if(!lastGrounded) {wasAirborne = true; takeoffAbs = t;}
            }
            public override void Sample(float time, float dt) { if(target == null) return; sampleCount++; SampleGround(time); result.detail = transitionCount + " grounding transition(s)"; elapsed = time - startTime; }
            public override void Finish(float endTime) { result.transitions = transitionCount; result.maximum = transitionCount; result.last = lastGrounded ? 1f : 0f; result.first = lastGrounded ? 1f : 0f; FinishGround(false); }
        }
        private sealed class LandingTimeAdapter : GroundAwareAdapter
        {
            public override void Start(GameObject go, Config c, float t)
            {
                Begin(go, c, t);
                if(go == null) return;
                result.unit = "s"; result.kind = c.kind;
                lastGrounded = IsGrounded(go, c.component); haveGrounded = true;
                result.neverAirborne = lastGrounded; result.landed = lastGrounded;
                if(!lastGrounded) {wasAirborne = true; takeoffAbs = t;}
            }
            public override void Sample(float time, float dt)
            {
                if(target == null) return;
                SampleGround(time);
                result.detail = landed ? "Air time " + result.airTime.ToString("F3", CultureInfo.InvariantCulture) + " s" :
                    (wasAirborne ? "Not yet landed" : "No takeoff observed");
                elapsed = time - startTime;
            }
            public override void Finish(float endTime)
            {
                if(!landed) { result.valid = false; FinishGround(true); return; }
                FinishGround(true);
                result.valid = true;
            }
        }
        private sealed class RotationAdapter : TimedAdapter
        {
            private Quaternion startRotation, lastRotation;
            private float cumulative, maxNet, angularSpeedMaximum, angularSpeedSum, minAngularSpeed = float.MaxValue;
            private int angularSpeedSamples;
            private bool initialized;
            public override void Start(GameObject go, Config c, float t)
            {
                Begin(go, c, t);
                if(go == null) return;
                startRotation = lastRotation = go.transform.rotation;
                result.unit = "degrees"; result.kind = c.kind;
            }
            public override void Sample(float time, float dt)
            {
                if(target == null) return;
                Quaternion current = target.transform.rotation;
                float stepAngle = Quaternion.Angle(lastRotation, current);
                cumulative += stepAngle;
                float net = Quaternion.Angle(startRotation, current);
                maxNet = Mathf.Max(maxNet, net);
                if(dt > 1e-6f)
                {
                    float speedDegPerSec = stepAngle / dt;
                    angularSpeedMaximum = Mathf.Max(angularSpeedMaximum, speedDegPerSec);
                    angularSpeedSum += speedDegPerSec;
                    angularSpeedSamples++;
                    minAngularSpeed = Mathf.Min(minAngularSpeed, speedDegPerSec);
                    result.average = angularSpeedSum / angularSpeedSamples;
                    result.minimum = minAngularSpeed;
                }
                lastRotation = current;
                result.cumulativeRotation = cumulative;
                result.netRotation = net;
                result.maximum = cumulative;
                result.last = net;
                result.first = 0f;
                result.detail = "Cumulative " + cumulative.ToString("F2", CultureInfo.InvariantCulture) +
                    " deg; net " + net.ToString("F2", CultureInfo.InvariantCulture) + " deg";
                elapsed = time - startTime;
            }
            public override void Finish(float endTime)
            {
                result.cumulativeRotation = cumulative;
                result.netRotation = target != null ? Quaternion.Angle(startRotation, target.transform.rotation) : result.netRotation;
                result.maximum = cumulative;
                result.last = result.netRotation;
            }
        }

        private sealed class Entry
        {
            public Config config;
            public IAdapter adapter;
            public bool started, finished;
            public float startTime, lastTime, minInterval, maxInterval, intervalSum, firstSampleTime, lastSampleTime;
            public int sampleCount, startFrame, lastFrame;
            public Clock startClock, lastClock;
            public float requestedDuration;
            public string phaseLabel;
            public Result lastResult;
        }
        public sealed class Session
        {
            private readonly List<Entry> entries = new List<Entry>();
            private bool started, finished;
            private float requestedDuration;
            private Clock startClock, lastClock;
            private Result[] finalResults = Array.Empty<Result>();
            public bool Active => started && !finished;
            public Result[] Results
            {
                get
                {
                    if(finished) return finalResults ?? Array.Empty<Result>();
                    if(!started) return Array.Empty<Result>();
                    return entries.Select(CurrentResult).ToArray();
                }
            }
            private GameObject defaultTarget;
        public void Start(Config[] configs, GameObject defaultTarget, float now) =>
                Start(configs, defaultTarget, Clock.All(now), 0f);
            public void Start(Config[] configs, GameObject defaultTarget, Clock clock, float requested = 0f)
            {
                Validate(configs);
                entries.Clear(); finalResults = Array.Empty<Result>();
                started = true; finished = false;
                requestedDuration = requested;
                startClock = lastClock = clock;
                foreach(var config in configs)
                {
                    GameObject target = null;
                    string targetName = config.target;
                    if(string.IsNullOrWhiteSpace(targetName) && defaultTarget != null)
                    {
                        target = defaultTarget; targetName = defaultTarget.name;
                    }
                    else
                    {
                        try { target = RuntimeChecks.Resolve(targetName); }
                        catch { target = null; }
                    }
                    IAdapter adapter = null;
                    string adapterError = null;
                    try { adapter = Create(config, target); }
                    catch(Exception e) { adapterError = e.Message; }
                    var entry = new Entry {config = config, adapter = adapter, phaseLabel = config.phase > 0 ? "phase " + config.phase : "sequence",
                        requestedDuration = config.phase > 0 ? 0f : requested};
                    if(adapter == null)
                    {
                        entry.finished = true;
                        entry.lastResult = new Result {kind = config.kind, target = targetName, valid = false,
                            error = adapterError ?? "Unknown measurement kind", reason = adapterError ?? "Unknown measurement kind",
                            status = "invalid", timeDomain = config.timeDomain, timeOrigin = config.timeOrigin,
                            dimension = config.dimension, phase = entry.phaseLabel};
                    }
                    entries.Add(entry);
                    if(config.phase <= 0 && adapter != null) StartEntry(entry, target, clock);
                }
            }
            private void StartEntry(Entry e, GameObject target, Clock clock)
            {
                if(e.started || e.finished) return;
                e.startClock = e.lastClock = clock;
                e.startFrame = e.lastFrame = clock.frame;
                e.startTime = e.lastTime = e.firstSampleTime = e.lastSampleTime = Select(clock, e.config.timeDomain);
                e.minInterval = float.MaxValue; e.maxInterval = 0f; e.intervalSum = 0f;
                e.sampleCount = 0;
                try
                {
                    if(e.adapter is ITimedAdapter timed) timed.Start(target, e.config, e.startTime);
                    else e.adapter.Start(target, e.config);
                    e.started = true;
                    e.lastResult = e.adapter.Result;
                }
                catch(Exception ex)
                {
                    e.started = true; e.finished = true;
                    e.lastResult = new Result {kind = e.config.kind, target = target != null ? target.name : e.config.target,
                        valid = false, error = ex.Message, reason = ex.Message, status = "invalid"};
                }
            }
            public void BeginPhase(int phaseNumber, string label, Clock clock, float phaseDuration = 0f)
            {
                if(!started || finished) return;
                lastClock = clock;
                foreach(var e in entries)
                {
                    if(e.config.phase == phaseNumber && !e.started && !e.finished)
                    {
                        e.phaseLabel = string.IsNullOrWhiteSpace(label) ? "phase " + phaseNumber : label.Trim();
                        e.requestedDuration = Mathf.Max(0f, phaseDuration);
                    GameObject target = null;
                    try { target = RuntimeChecks.Resolve(e.config.target); } catch { }
                    if(target == null && string.IsNullOrWhiteSpace(e.config.target)) target = defaultTarget;
                    StartEntry(e, target, clock);
                    }
                }
            }
            public void EndPhase(int phaseNumber, Clock clock)
            {
                if(!started || finished) return;
                lastClock = clock;
                foreach(var e in entries)
                {
                    if(e.config.phase != phaseNumber || !e.started || e.finished) continue;
                    SampleEntry(e, null, clock);
                    try
                    {
                        if(e.adapter is ITimedAdapter timed) timed.Finish(Select(clock, e.config.timeDomain));
                        else e.adapter.Finish();
                    }
                    catch(Exception ex) { e.lastResult = Invalid(e, ex.Message); }
                    e.finished = true;
                    var result = Decorate(e);
                    e.lastResult = result;
                }
            }
            public void Sample(float now) => Sample(Clock.All(now));
            public void Sample(Clock clock)
            {
                if(!started || finished) return;
                lastClock = clock;
                foreach(var e in entries)
                {
                    if(!e.started || e.finished) continue;
                    SampleEntry(e, null, clock);
                }
            }
            private void SampleEntry(Entry e, object unused, Clock clock)
            {
                float now = Select(clock, e.config.timeDomain);
                if(now <= e.lastTime + 1e-6f) return;
                float dt = now - e.lastTime;
                try { e.adapter.Sample(now, dt); }
                catch(Exception ex) { e.lastResult = Invalid(e, ex.Message); return; }
                e.sampleCount++;
                if(e.sampleCount == 1) e.firstSampleTime = now;
                e.lastSampleTime = now;
                e.lastTime = now;
                e.lastFrame = clock.frame;
                e.lastClock = clock;
                e.minInterval = Mathf.Min(e.minInterval, dt);
                e.maxInterval = Mathf.Max(e.maxInterval, dt);
                e.intervalSum += dt;
                e.lastResult = e.adapter.Result;
            }
            public void Finish() => Finish(lastClock);
            public void Finish(Clock clock)
            {
                if(!started || finished) return;
                lastClock = clock;
                foreach(var e in entries)
                {
                    if(e.finished) continue;
                    if(!e.started)
                    {
                        e.finished = true;
                        e.lastResult = new Result {kind = e.config.kind, target = e.config.target, valid = false,
                            status = "invalid", reason = "Phase " + e.config.phase + " was not active during the measurement.",
                            error = "Phase " + e.config.phase + " was not active during the measurement.",
                            detail = "Phase was not active", timeDomain = e.config.timeDomain,
                            timeOrigin = e.config.timeOrigin, dimension = e.config.dimension, phase = e.phaseLabel};
                        continue;
                    }
                    SampleEntry(e, null, clock);
                    try
                    {
                        if(e.adapter is ITimedAdapter timed) timed.Finish(Select(clock, e.config.timeDomain));
                        else e.adapter.Finish();
                    }
                    catch(Exception ex) { e.lastResult = Invalid(e, ex.Message); }
                    e.finished = true;
                    e.lastResult = Decorate(e);
                }
                finished = true;
                finalResults = entries.Select(x => x.lastResult ?? Decorate(x)).ToArray();
            }
            private Result CurrentResult(Entry e)
            {
                if(e.finished && e.lastResult != null) return e.lastResult;
                if(!e.started) return new Result {kind = e.config.kind, target = e.config.target, valid = false,
                    status = "inconclusive", reason = "Phase " + e.config.phase + " is not active yet.",
                    phase = e.phaseLabel, timeDomain = e.config.timeDomain, timeOrigin = e.config.timeOrigin,
                    dimension = e.config.dimension};
                if(e.lastResult == null) e.lastResult = e.adapter.Result;
                var r = Decorate(e);
                if(r.landingTime == 0f && r.landingStatus == "notLanded")
                {
                    r.valid = false; r.reason = "Landing has not been observed yet."; r.status = "notLanded";
                }
                return r;
            }
            private Result Invalid(Entry e, string message) => new Result {
                kind = e.config.kind, target = e.config.target, valid = false, error = message, reason = message,
                status = "invalid", detail = message, timeDomain = e.config.timeDomain,
                timeOrigin = e.config.timeOrigin, dimension = e.config.dimension, phase = e.phaseLabel};
            private Result Decorate(Entry e)
            {
                var source = e.lastResult ?? (e.adapter != null ? e.adapter.Result : null) ?? new Result();
                var r = JsonUtility.FromJson<Result>(JsonUtility.ToJson(source)) ?? new Result();
                r.kind = e.config.kind;
                if(string.IsNullOrWhiteSpace(r.target)) r.target = e.config.target;
                r.phase = e.phaseLabel;
                r.timeDomain = NormalizeDomain(e.config.timeDomain);
                r.timeOrigin = NormalizeOrigin(e.config.timeOrigin);
                r.dimension = NormalizeDimension(e.config.dimension);
                r.sampleCount = e.sampleCount;
                r.frameCount = Mathf.Max(0, e.lastFrame - e.startFrame);
                r.requestedDuration = e.requestedDuration;
                r.actualDuration = Mathf.Max(0f, Select(e.lastClock, e.config.timeDomain) - Select(e.startClock, e.config.timeDomain));
                r.simulatedDuration = Mathf.Max(0f, e.lastClock.scaled - e.startClock.scaled);
                r.realDuration = Mathf.Max(0f, e.lastClock.real - e.startClock.real);
                r.firstTimestamp = Mathf.Max(0f, e.firstSampleTime - e.startTime);
                r.lastTimestamp = Mathf.Max(0f, e.lastSampleTime - e.startTime);
                r.minimumInterval = e.sampleCount > 0 && e.minInterval < float.MaxValue ? e.minInterval : 0f;
                r.maximumInterval = e.maxInterval;
                r.averageInterval = e.sampleCount > 0 ? (e.lastSampleTime - e.startTime) / e.sampleCount : 0f;
                if(r.valid && e.sampleCount == 0)
                {
                    r.valid = false;
                    r.status = "invalid";
                    r.reason = "No samples were collected.";
                    if(string.IsNullOrEmpty(r.error)) r.error = r.reason;
                }
                else if(r.valid)
                {
                    if(string.IsNullOrEmpty(r.status) || r.status == "invalid") r.status = "valid";
                }
                else
                {
                    if(string.IsNullOrEmpty(r.status) || r.status == "valid") r.status = "invalid";
                    if(string.IsNullOrEmpty(r.reason)) r.reason = r.error;
                    if(string.IsNullOrEmpty(r.error)) r.error = r.reason;
                }
                return r;
            }
            private static float Select(Clock clock, string domain)
            {
                switch(NormalizeDomain(domain))
                {
                    case "real": return clock.real;
                    case "fixed": return clock.fixedTime;
                    default: return clock.scaled;
                }
            }
        }
    }
}
