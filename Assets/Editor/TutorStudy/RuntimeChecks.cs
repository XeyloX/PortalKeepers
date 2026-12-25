using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Portable runtime assertions. They never reference project gameplay types.
    public static class RuntimeChecks
    {
        [Serializable] public class Step
        {
            public string label, kind, target, component, property, expected;
            public string[] alternatives;
            public Vector3 vector;
            public float tolerance = .01f, distance, maxDistance;
            public bool manual;
        }
        [Serializable] public class Check
        {
            public string label, detail;
            public bool passed;
        }

        private static readonly string[] Kinds = {
            "movement", "grounded", "navigation", "waiting",
            "exists", "object", "selected", "active",
            "component", "componentAbsent", "componentEnabled", "enabled", "trigger",
            "position", "rotation", "scale", "tag", "layer", "parent", "prefabInstance",
            "script", "mesh", "property", "asset", "folder", "scriptAsset",
            "saved", "sceneSaved", "sceneOpen", "package", "inputSystem"
        };
        private static readonly string[] BoolKinds = {"active", "trigger", "componentEnabled", "enabled"};
        private static readonly string[] ComponentKinds = {
            "component", "componentAbsent", "componentEnabled", "enabled", "trigger", "script", "property"
        };
        private static readonly string[] MovementStayed = {
            "false", "none", "no", "still", "stationary", "stay", "staystill",
            "notmoved", "didnotmove", "nomove", "unmoved"
        };

        public static bool Supports(string kind) =>
            !string.IsNullOrWhiteSpace(kind) &&
            Kinds.Any(k => string.Equals(k, kind.Trim(), StringComparison.OrdinalIgnoreCase));

        public static void Validate(Step[] steps)
        {
            if(steps == null || steps.Length < 1 || steps.Length > 100)
                throw new ArgumentException("Expected 1-100 non-manual runtime checks");
            foreach(var s in steps)
            {
                if(s == null || s.manual || string.IsNullOrWhiteSpace(s.kind))
                    throw new ArgumentException("Expected 1-100 non-manual runtime checks");
                if(!Finite(s.tolerance) || s.tolerance < 0 || s.tolerance > 10000)
                    throw new ArgumentException("Invalid runtime tolerance");
                if(!Finite(s.distance) || s.distance < 0 || s.distance > 10000)
                    throw new ArgumentException("Invalid runtime distance");
                if(!Finite(s.maxDistance) || s.maxDistance < 0 || s.maxDistance > 10000)
                    throw new ArgumentException("Invalid runtime maximum distance");
                if(!Finite(s.vector.x) || !Finite(s.vector.y) || !Finite(s.vector.z))
                    throw new ArgumentException("Invalid runtime vector");
                if(s.alternatives != null &&
                   (s.alternatives.Length > 32 || s.alternatives.Any(string.IsNullOrWhiteSpace)))
                    throw new ArgumentException("Invalid runtime alternatives");
            }
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static Check[] Evaluate(Step[] steps)
        {
            Validate(steps);
            return steps.Select(s => Evaluate(s, null)).ToArray();
        }
        public static Check[] Evaluate(Step[] steps, Func<GameObject, Vector3?> baseline)
        {
            Validate(steps);
            return steps.Select(s => Evaluate(s, baseline)).ToArray();
        }
        public static Check Evaluate(Step s) => Evaluate(s, null);

        public static Check Evaluate(Step s, Func<GameObject, Vector3?> baseline)
        {
            if(s == null) return new Check {label = "Invalid check", detail = "Missing runtime assertion"};
            string written = (s.kind ?? "").Trim();
            string kind = Kinds.FirstOrDefault(k =>
                string.Equals(k, written, StringComparison.OrdinalIgnoreCase));
            string label = string.IsNullOrWhiteSpace(s.label) ? (s.kind + " " + s.target).Trim() : s.label;
            try
            {
                if(s.manual) return Result(label, false, "Manual checks are not automated runtime assertions.");
                if(!Finite(s.tolerance) || s.tolerance < 0 || s.tolerance > 10000)
                    return Result(label, false, "Invalid tolerance.");
                if(!Finite(s.distance) || s.distance < 0 || s.distance > 10000)
                    return Result(label, false, "Invalid distance.");
                if(!Finite(s.maxDistance) || s.maxDistance < 0 || s.maxDistance > 10000)
                    return Result(label, false, "Invalid maximum distance.");
                if(!Finite(s.vector.x) || !Finite(s.vector.y) || !Finite(s.vector.z))
                    return Result(label, false, "Invalid vector.");
                if(s.alternatives != null &&
                   (s.alternatives.Length > 32 || s.alternatives.Any(string.IsNullOrWhiteSpace)))
                    return Result(label, false, "Invalid alternatives.");
                switch(kind)
                {
                    case "grounded":
                        return Grounded(label, s);
                    case "navigation":
                        return Navigation(label, s);
                    case "waiting":
                        return Waiting(label, s);
                    case "movement":
                        return Movement(label, s, baseline);
                    case "exists":
                    case "object":
                    case "selected":
                    case "active":
                    case "component":
                    case "componentAbsent":
                    case "componentEnabled":
                    case "enabled":
                    case "trigger":
                    case "position":
                    case "rotation":
                    case "scale":
                    case "tag":
                    case "layer":
                    case "parent":
                    case "prefabInstance":
                    case "script":
                    case "mesh":
                    case "property":
                    case "asset":
                    case "folder":
                    case "scriptAsset":
                    case "saved":
                    case "sceneSaved":
                    case "sceneOpen":
                    case "package":
                    case "inputSystem":
                        return Generic(label, s, kind);
                    default:
                        return Result(label, false, "Unsupported runtime assertion kind: " + s.kind);
                }
            }
            catch(Exception e)
            {
                return Result(label, false, e.Message);
            }
        }

        private static Check Grounded(string label, Step s)
        {
            var go = Resolve(s.target);
            var cc = go.GetComponent<CharacterController>();
            if(!cc) return Result(label, false, "Missing CharacterController on " + s.target);
            if(!bool.TryParse(s.expected, out bool expectedGround))
                return Result(label, false, "Expected true or false.");
            if(!go.activeInHierarchy || !cc.enabled)
                return Result(label, false, s.target + " CharacterController is inactive.");
            bool grounded = cc.isGrounded;
            return Result(label, grounded == expectedGround, $"{s.target} grounded={grounded}");
        }

        private static Check Waiting(string label, Step s)
        {
            var go = Resolve(s.target);
            var agent = go.GetComponent<NavMeshAgent>();
            if(!agent) return Result(label, false, "Missing NavMeshAgent on " + s.target);
            if(!bool.TryParse(s.expected, out bool expectedStop))
                return Result(label, false, "Expected true or false.");
            bool valid = agent.isActiveAndEnabled && agent.isOnNavMesh;
            string detail = valid
                ? $"{s.target} onNavMesh={agent.isOnNavMesh} stopped={agent.isStopped}"
                : $"{s.target} active={agent.isActiveAndEnabled} onNavMesh={agent.isOnNavMesh}";
            return Result(label, valid && agent.isStopped == expectedStop, detail);
        }

        private static Check Navigation(string label, Step s)
        {
            var go = Resolve(s.target);
            var agent = go.GetComponent<NavMeshAgent>();
            if(!agent) return Result(label, false, "Missing NavMeshAgent on " + s.target);
            bool valid = agent.isActiveAndEnabled && agent.isOnNavMesh;
            string detail = valid
                ? $"{s.target} onNavMesh={agent.isOnNavMesh} pending={agent.pathPending} hasPath={agent.hasPath} status={agent.pathStatus} stopped={agent.isStopped} remaining={agent.remainingDistance:F2}"
                : $"{s.target} active={agent.isActiveAndEnabled} onNavMesh={agent.isOnNavMesh}";
            if(bool.TryParse(s.expected, out bool expected))
            {
                bool usable = valid && !agent.pathPending &&
                    (!agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathComplete);
                return Result(label, expected ? usable : !valid, detail);
            }
            if(string.IsNullOrWhiteSpace(s.expected) && s.distance <= 0)
            {
                bool usable = valid && !agent.pathPending &&
                    (!agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathComplete);
                return Result(label, usable, detail);
            }
            string state = (s.expected ?? "").Trim().ToLowerInvariant()
                .Replace("_", "").Replace(" ", "").Replace("-", "");
            float limit;
            if(string.IsNullOrWhiteSpace(state) && s.distance > 0)
                limit = s.distance;
            else if(TryDistance(state, out limit)) { }
            else
            {
                bool ok;
                switch(state)
                {
                    case "moving":
                    case "active":
                        ok = valid && agent.hasPath && !agent.isStopped &&
                            agent.pathStatus == NavMeshPathStatus.PathComplete;
                        break;
                    case "stopped":
                    case "waiting":
                    case "idle":
                        ok = valid && agent.isStopped;
                        break;
                    case "onmesh":
                    case "onnavmesh":
                        ok = valid;
                        break;
                    case "haspath":
                        ok = valid && agent.hasPath;
                        break;
                    case "complete":
                    case "path":
                        ok = valid && !agent.pathPending && agent.hasPath &&
                            agent.pathStatus == NavMeshPathStatus.PathComplete;
                        break;
                    case "partial":
                        ok = valid && !agent.pathPending && agent.hasPath &&
                            agent.pathStatus == NavMeshPathStatus.PathPartial;
                        break;
                    case "invalid":
                        ok = valid && !agent.pathPending &&
                            agent.pathStatus == NavMeshPathStatus.PathInvalid;
                        break;
                    case "reached":
                    case "arrived":
                    case "atdestination":
                        ok = valid && !agent.pathPending && agent.hasPath &&
                            agent.pathStatus == NavMeshPathStatus.PathComplete &&
                            !float.IsInfinity(agent.remainingDistance) &&
                            agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, s.tolerance);
                        break;
                    default:
                        return Result(label, false,
                            "Expected true, false or a navigation state such as onNavMesh, moving, stopped, complete, partial or reached.");
                }
                return Result(label, ok, detail);
            }
            if(limit < 0 || !Finite(limit))
                return Result(label, false, "Invalid navigation distance.");
            bool within = valid && agent.hasPath && !agent.pathPending &&
                !float.IsInfinity(agent.remainingDistance) &&
                agent.remainingDistance <= limit + s.tolerance;
            return Result(label, within, detail + " maximum=" + limit.ToString("F2", CultureInfo.InvariantCulture));
        }
        private static bool TryDistance(string state, out float distance) =>
            float.TryParse(state, NumberStyles.Float, CultureInfo.InvariantCulture, out distance);

        private static Check Movement(string label, Step s, Func<GameObject, Vector3?> baseline)
        {
            var go = Resolve(s.target);
            if(!go.activeInHierarchy)
                return Result(label, false, s.target + " is inactive.");
            string expected = (s.expected ?? "").Trim();
            string normalized = expected.ToLowerInvariant()
                .Replace("_", "").Replace("-", "").Replace(" ", "");
            bool stayed = MovementStayed.Contains(normalized, StringComparer.Ordinal);
            float minimum = s.distance;
            if(!stayed)
            {
                if(minimum <= 0 &&
                   !float.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out minimum))
                    minimum = .1f;
                if(!Finite(minimum) || minimum <= 0 || minimum > 10000)
                    return Result(label, false, "Expected a positive movement distance.");
                if(s.maxDistance > 0 && s.maxDistance < minimum)
                    return Result(label, false, "Maximum movement is below the minimum movement distance.");
            }
            else if(s.distance > 0)
                return Result(label, false, "A stayed check cannot also require a positive movement distance.");
            Vector3 start;
            if(s.vector != Vector3.zero) start = s.vector;
            else
            {
                Vector3? captured = baseline != null ? baseline(go) : null;
                if(!captured.HasValue)
                    return Result(label, false, "Movement requires a sequence baseline or explicit start vector.");
                start = captured.Value;
            }
            float moved = Vector3.Distance(go.transform.position, start);
            if(stayed)
            {
                float allowed = s.maxDistance > 0 ? s.maxDistance : s.tolerance;
                return Result(label, moved <= allowed,
                    $"{s.target} moved {moved:F3} m, expected at most {allowed:F3} m");
            }
            float slack = Mathf.Clamp(s.tolerance, 0, minimum);
            string detail = $"{s.target} moved {moved:F3} m, expected at least {minimum:F3} m";
            bool ok = moved > .0001f && moved + slack >= minimum;
            if(s.maxDistance > 0)
            {
                ok &= moved <= s.maxDistance + slack;
                detail += $" and at most {s.maxDistance:F3} m";
            }
            return Result(label, ok, detail);
        }

        private static Check Generic(string label, Step s, string kind)
        {
            if((kind == "component" || kind == "componentAbsent" || kind == "componentEnabled" ||
                kind == "enabled" || kind == "trigger" || kind == "script" || kind == "property") &&
               string.IsNullOrWhiteSpace(s.component))
                return Result(label, false, "Component is required for " + kind + ".");
            if(kind == "property" && string.IsNullOrWhiteSpace(s.property))
                return Result(label, false, "Property is required for property checks.");
            if(kind == "property" && s.expected == null)
                return Result(label, false, "Expected value is required for property checks.");
            bool expected = false;
            if(BoolKinds.Contains(kind, StringComparer.Ordinal) &&
               !bool.TryParse(s.expected, out expected))
                return Result(label, false, "Expected true or false.");
            string mapped = kind == "object" ? "exists" :
                kind == "componentEnabled" ? "enabled" :
                kind == "sceneSaved" ? "saved" : kind;
            var lesson = new Lessons.Step {
                kind = mapped,
                target = s.target,
                component = s.component,
                property = s.property,
                value = s.expected,
                expected = expected,
                position = s.vector,
                tolerance = s.tolerance,
                alternatives = s.alternatives
            };
            var result = Lessons.Evaluate(lesson);
            if(result.passed)
            {
                string subject = string.IsNullOrWhiteSpace(s.target) ? s.kind : s.kind + " " + s.target;
                if(!string.IsNullOrWhiteSpace(s.property)) subject += " " + s.property;
                return Result(label, true, subject + " verified");
            }
            return Result(label, false, result.detail);
        }

        private static Check Result(string label, bool passed, string detail) =>
            new Check {label = label, passed = passed, detail = passed ? "Verified - " + detail : detail};

        public static GameObject Resolve(string target)
        {
            if(string.IsNullOrWhiteSpace(target)) throw new ArgumentException("Target is required.");
            var scene = SceneManager.GetActiveScene();
            if(!scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("No loaded scene.");
            var matches = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Where(t => target.Contains("/") ? TransformPath(t) == target : t.name == target)
                .Select(t => t.gameObject).ToArray();
            if(matches.Length == 0)
                throw new InvalidOperationException("No matching scene object for " + target + ".");
            if(matches.Length > 1)
                throw new InvalidOperationException("More than one match for " + target + ". Use a hierarchy path.");
            return matches[0];
        }
        private static string TransformPath(Transform t)
        {
            string path = t.name;
            for(var p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }
    }

    // Alias kept for callers that use the full "runtime assertion" name.
    public static class RuntimeAssertions
    {
        public class Step : RuntimeChecks.Step {}
        public class Check : RuntimeChecks.Check {}
        private static Check Convert(RuntimeChecks.Check c) =>
            new Check {label = c.label, passed = c.passed, detail = c.detail};
        public static void Validate(Step[] steps) => RuntimeChecks.Validate(steps);
        public static Check Evaluate(Step s) => Convert(RuntimeChecks.Evaluate(s));
        public static Check[] Evaluate(Step[] steps) =>
            RuntimeChecks.Evaluate(steps).Select(Convert).ToArray();
    }
}
