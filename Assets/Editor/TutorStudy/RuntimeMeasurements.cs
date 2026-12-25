using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Bounded aggregate measurements. No unbounded sample buffers and no project types.
    public static class RuntimeMeasurements
    {
        [Serializable] public class Config
        {
            public string kind, target, adapter, component;
        }
        [Serializable] public class Result
        {
            public string kind, target, unit, detail, error;
            public bool valid;
            public float minimum, maximum, average, first, last, landingTime;
            public int transitions;
            public Vector3 vector;
        }
        public interface IAdapter
        {
            void Start(GameObject target, Config config);
            void Sample(float time, float deltaTime);
            void Finish();
            Result Result {get;}
        }

        public const int MaxConfigs = 16;
        private static readonly string[] Builtin = {
            "displacement", "speed", "velocity", "peakHeight", "jumpHeight",
            "grounding", "groundedTransitions", "landingTime", "rotation"
        };
        private static readonly Dictionary<string, Func<GameObject, Config, IAdapter>> Custom =
            new Dictionary<string, Func<GameObject, Config, IAdapter>>(StringComparer.OrdinalIgnoreCase);

        // Optional project adapter extension point. It is never needed for built-ins.
        public static void RegisterAdapter(string name, Func<GameObject, Config, IAdapter> factory)
        {
            if(string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Adapter name is required.");
            if(factory == null) throw new ArgumentNullException(nameof(factory));
            Custom[name.Trim()] = factory;
        }
        public static bool UnregisterAdapter(string name) =>
            !string.IsNullOrWhiteSpace(name) && Custom.Remove(name.Trim());

        public static bool IsBuiltin(string kind) =>
            !string.IsNullOrWhiteSpace(kind) &&
            Array.Exists(Builtin, x => string.Equals(x, kind.Trim(), StringComparison.OrdinalIgnoreCase));

        public static void Validate(Config[] configs)
        {
            if(configs == null) return;
            if(configs.Length < 1 || configs.Length > MaxConfigs)
                throw new ArgumentException("Expected 1-16 runtime measurements");
            foreach(var c in configs)
            {
                if(c == null || string.IsNullOrWhiteSpace(c.kind))
                    throw new ArgumentException("Runtime measurement kind is required.");
                string adapter = string.IsNullOrWhiteSpace(c.adapter) ? c.kind.Trim() : c.adapter.Trim();
                if(!IsBuiltin(adapter) && !Custom.ContainsKey(adapter))
                    throw new ArgumentException("Unknown runtime measurement kind or adapter: " + adapter);
                if(c.target != null && c.target.Length > 256)
                    throw new ArgumentException("Invalid measurement target");
            }
        }

        public sealed class Session
        {
            private readonly List<IAdapter> adapters = new List<IAdapter>();
            private float lastTime;
            private bool started;
            public bool Active {get;private set;}
            public Result[] Results {get;private set;} = Array.Empty<Result>();

            public void Start(Config[] configs, GameObject defaultTarget, float now)
            {
                adapters.Clear();
                Results = Array.Empty<Result>();
                Active = false;
                if(configs == null || configs.Length == 0) return;
                Validate(configs);
                foreach(var config in configs)
                {
                    GameObject go = string.IsNullOrWhiteSpace(config.target) ? defaultTarget : RuntimeChecks.Resolve(config.target);
                    if(!go) throw new ArgumentException("Measurement target is missing: " + config.target);
                    string adapter = string.IsNullOrWhiteSpace(config.adapter) ? config.kind.Trim() : config.adapter.Trim();
                    IAdapter instance;
                    if(Custom.TryGetValue(adapter, out var factory))
                        instance = factory(go, config) ?? throw new InvalidOperationException("Measurement adapter returned null: " + adapter);
                    else instance = CreateBuiltin(adapter);
                    instance.Start(go, config);
                    adapters.Add(instance);
                }
                lastTime = now;
                started = true;
                Active = adapters.Count > 0;
            }

            public void Sample(float now)
            {
                if(!Active || !started) return;
                float dt = Mathf.Max(0, now - lastTime);
                lastTime = now;
                foreach(var a in adapters)
                {
                    try {a.Sample(now, dt);}
                    catch(Exception e) {Debug.LogWarning("Tutor measurement sample failed: " + e.GetType().Name);}
                }
            }

            public Result[] Finish()
            {
                if(!Active)
                {
                    Active = false;
                    return Results;
                }
                Active = false;
                var list = new List<Result>();
                foreach(var a in adapters)
                {
                    try
                    {
                        a.Finish();
                        var r = a.Result ?? new Result {valid = false, error = "Adapter returned no result"};
                        list.Add(r);
                    }
                    catch(Exception e)
                    {
                        list.Add(new Result {valid = false, error = e.GetType().Name + ": " + e.Message, detail = "Measurement failed: " + e.Message});
                    }
                }
                Results = list.ToArray();
                adapters.Clear();
                return Results;
            }

            private static IAdapter CreateBuiltin(string kind)
            {
                switch(kind.ToLowerInvariant())
                {
                    case "displacement": return new DisplacementAdapter();
                    case "speed": return new SpeedAdapter();
                    case "velocity": return new VelocityAdapter();
                    case "peakheight":
                    case "jumpheight": return new HeightAdapter(kind.ToLowerInvariant() == "jumpheight");
                    case "grounding":
                    case "groundedtransitions":
                    case "landingtime": return new GroundingAdapter(kind.ToLowerInvariant() == "landingtime");
                    case "rotation": return new RotationAdapter();
                    default: throw new ArgumentException("Unknown runtime measurement kind: " + kind);
                }
            }
        }

        public static bool IsGrounded(GameObject go)
        {
            if(!go || !go.activeInHierarchy) return false;
            var cc = go.GetComponent<CharacterController>();
            if(cc) return cc.enabled && cc.isGrounded;
            var collider = go.GetComponentInChildren<Collider>();
            if(collider && collider.enabled)
            {
                var bounds = collider.bounds;
                float distance = bounds.extents.y + .08f;
                var hits = Physics.RaycastAll(bounds.center, Vector3.down, distance, ~0, QueryTriggerInteraction.Ignore);
                foreach(var hit in hits)
                {
                    if(!hit.collider || hit.collider.gameObject == go ||
                       hit.collider.transform.IsChildOf(go.transform)) continue;
                    return true;
                }
            }
            var body = go.GetComponent<Rigidbody>();
            return body && !body.isKinematic && body.linearVelocity.y <= .05f &&
                Physics.Raycast(go.transform.position, Vector3.down, .12f, ~0, QueryTriggerInteraction.Ignore);
        }

        private static Result Base(Config c, string unit) =>
            new Result {kind = c.kind, target = c.target ?? "", unit = unit, valid = true};

        private sealed class DisplacementAdapter : IAdapter
        {
            private GameObject target;
            private Config config;
            private Vector3 start;
            private float peak;
            public Result Result {get;private set;}
            public void Start(GameObject target, Config config)
            {
                this.target = target; this.config = config;
                start = target.transform.position;
                peak = 0;
                Result = null;
            }
            public void Sample(float time, float dt)
            {
                if(!target) return;
                peak = Mathf.Max(peak, Vector3.Distance(start, target.transform.position));
            }
            public void Finish()
            {
                float last = target ? Vector3.Distance(start, target.transform.position) : peak;
                Result = Base(config, "m");
                Result.minimum = 0;
                Result.maximum = peak;
                Result.last = last;
                Result.vector = target ? target.transform.position - start : Vector3.zero;
                Result.detail = "displacement peak " + peak.ToString("F3") + " m, final " + last.ToString("F3") + " m";
            }
        }
        private sealed class SpeedAdapter : IAdapter
        {
            private GameObject target;
            private Config config;
            private Vector3 lastPos;
            private float total, elapsed, peak, lastSpeed;
            public Result Result {get;private set;}
            public void Start(GameObject target, Config config)
            {
                this.target = target; this.config = config;
                lastPos = target.transform.position; total = elapsed = peak = lastSpeed = 0;
                Result = null;
            }
            public void Sample(float time, float dt)
            {
                if(!target) return;
                var pos = target.transform.position;
                float distance = Vector3.Distance(pos, lastPos);
                lastPos = pos;
                total += distance;
                elapsed += Mathf.Max(0, dt);
                lastSpeed = dt > .00001f ? distance / dt : 0;
                peak = Mathf.Max(peak, lastSpeed);
            }
            public void Finish()
            {
                Result = Base(config, "m/s");
                Result.minimum = 0;
                Result.maximum = peak;
                Result.average = elapsed > .00001f ? total / elapsed : 0;
                Result.last = lastSpeed;
                Result.detail = "speed peak " + peak.ToString("F2") + " m/s, average " + Result.average.ToString("F2") + " m/s";
            }
        }
        private sealed class VelocityAdapter : IAdapter
        {
            private GameObject target;
            private Config config;
            private Vector3 lastPos, lastVelocity;
            private float peak, lastSpeed;
            public Result Result {get;private set;}
            public void Start(GameObject target, Config config)
            {
                this.target = target; this.config = config;
                lastPos = target.transform.position; peak = lastSpeed = 0; lastVelocity = Vector3.zero;
                Result = null;
            }
            public void Sample(float time, float dt)
            {
                if(!target) return;
                var pos = target.transform.position;
                if(dt > .00001f) lastVelocity = (pos - lastPos) / dt;
                lastPos = pos;
                lastSpeed = lastVelocity.magnitude;
                peak = Mathf.Max(peak, lastSpeed);
            }
            public void Finish()
            {
                Result = Base(config, "m/s");
                Result.minimum = 0;
                Result.maximum = peak;
                Result.last = lastSpeed;
                Result.vector = lastVelocity;
                Result.detail = "velocity magnitude peak " + peak.ToString("F2") + " m/s, final " + lastSpeed.ToString("F2") + " m/s";
            }
        }
        private sealed class HeightAdapter : IAdapter
        {
            private GameObject target;
            private Config config;
            private float startY, peak, landing;
            private bool airborne, landed;
            private readonly bool jump;
            public HeightAdapter(bool jump) {this.jump = jump;}
            public Result Result {get;private set;}
            public void Start(GameObject target, Config config)
            {
                this.target = target; this.config = config;
                startY = target.transform.position.y; peak = 0; landing = 0;
                airborne = !RuntimeMeasurements.IsGrounded(target); landed = false;
                Result = null;
            }
            public void Sample(float time, float dt)
            {
                if(!target) return;
                float height = target.transform.position.y - startY;
                peak = Mathf.Max(peak, height);
                bool grounded = RuntimeMeasurements.IsGrounded(target);
                if(!airborne && !grounded) airborne = true;
                if(airborne && grounded && peak > .001f && !landed)
                {
                    landed = true;
                    landing = time;
                }
            }
            public void Finish()
            {
                Result = Base(config, "m");
                Result.minimum = 0;
                Result.maximum = peak;
                Result.last = peak;
                Result.landingTime = landing;
                Result.detail = (jump ? "jump peak height " : "peak height ") + peak.ToString("F3") + " m" +
                    (landed ? ", landed at " + landing.ToString("F2") + " s" : "");
            }
        }
        private sealed class GroundingAdapter : IAdapter
        {
            private GameObject target;
            private Config config;
            private readonly bool landingOnly;
            private bool grounded, sawAirborne, landed;
            private float landing;
            private int transitions;
            public GroundingAdapter(bool landingOnly) {this.landingOnly = landingOnly;}
            public Result Result {get;private set;}
            public void Start(GameObject target, Config config)
            {
                this.target = target; this.config = config;
                grounded = RuntimeMeasurements.IsGrounded(target);
                sawAirborne = !grounded; landed = false; landing = 0; transitions = 0;
                Result = null;
            }
            public void Sample(float time, float dt)
            {
                if(!target) return;
                bool now = RuntimeMeasurements.IsGrounded(target);
                if(now != grounded)
                {
                    transitions++;
                    if(!now) sawAirborne = true;
                    else if(sawAirborne && !landed)
                    {
                        landed = true;
                        landing = time;
                    }
                    grounded = now;
                }
            }
            public void Finish()
            {
                Result = Base(config, landingOnly ? "s" : "transitions");
                Result.minimum = 0;
                Result.maximum = transitions;
                Result.last = grounded ? 1 : 0;
                Result.transitions = transitions;
                Result.landingTime = landing;
                Result.detail = landingOnly
                    ? "landing time " + landing.ToString("F2") + " s"
                    : "grounding transitions " + transitions + ", landed at " + landing.ToString("F2") + " s";
            }
        }
        private sealed class RotationAdapter : IAdapter
        {
            private GameObject target;
            private Config config;
            private Quaternion start, last;
            private float total, peak;
            public Result Result {get;private set;}
            public void Start(GameObject target, Config config)
            {
                this.target = target; this.config = config;
                start = last = target.transform.rotation; total = peak = 0;
                Result = null;
            }
            public void Sample(float time, float dt)
            {
                if(!target) return;
                var now = target.transform.rotation;
                float step = Quaternion.Angle(last, now);
                total += step;
                peak = Mathf.Max(peak, step);
                last = now;
            }
            public void Finish()
            {
                float final = target ? Quaternion.Angle(start, target.transform.rotation) : 0;
                Result = Base(config, "deg");
                Result.minimum = 0;
                Result.maximum = total;
                Result.average = peak;
                Result.last = final;
                Result.detail = "rotation total " + total.ToString("F1") + " deg, final delta " + final.ToString("F1") + " deg";
            }
        }
    }
}
