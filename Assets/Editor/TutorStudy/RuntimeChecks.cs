using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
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
            public string baseline, mode, relativeTo, reference;
            public Vector3 direction;
            public float directionTolerance = 5f;
            public string measurement, metric, comparison;
        }
        [Serializable] public class Check
        {
            public string label, detail;
            public bool passed;
            public string target, expected, actual, unit;
            public float tolerance;
            public string explanation, explanationBasis, likelyCause;
            public string kind, component, property;
        }

        public class Context
        {
            public Func<GameObject, Vector3?> Position;
            public Func<GameObject, Quaternion?> Rotation;
            public Func<GameObject, Vector3?> SequencePosition;
            public Func<GameObject, Quaternion?> SequenceRotation;
            public Func<GameObject, bool?> Grounded;
            public Func<Step, string> PropertyBaseline;
            public Func<Step, string> SequencePropertyBaseline;
            public RuntimeMeasurements.Result[] Measurements;
        }

        private static readonly string[] Kinds = {
            "movement", "grounded", "navigation", "waiting", "measurement", "cameraMovement", "projectSetting", "projectSettingAtLeast", "projectSettingAtMost",
            "performance", "performanceAtLeast", "performanceAtMost", "performanceEquals",
            "cursorLock", "cursorVisible", "applicationFocus", "gameViewFocus",
            "exists", "object", "selected", "active",
            "component", "componentAbsent", "componentEnabled", "enabled", "trigger",
            "position", "rotation", "scale", "tag", "layer", "parent", "prefabInstance",
            "script", "mesh", "property", "propertyChange", "asset", "folder", "scriptAsset",
            "saved", "sceneSaved", "sceneOpen", "package", "inputSystem"
        };
        private static readonly string[] BoolKinds = {"active", "trigger", "componentEnabled", "enabled", "cursorLock", "cursorVisible", "applicationFocus", "gameViewFocus"};
        private static readonly string[] MovementStayed = {
            "false", "none", "no", "still", "stationary", "stay", "staystill",
            "notmoved", "didnotmove", "nomove", "unmoved"
        };
        private static readonly string[] RotationModes = {"local", "world", "delta", "facing", "relative", "yaw", "pitch", "roll"};
        private static readonly string[] RotationChanged = {"moved", "changed", "rotated", "rotate", "any"};
        private static readonly string[] RotationStayed = {"still", "none", "stationary", "notrotated", "norotation", "unchanged"};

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
                if(!Finite(s.direction.x) || !Finite(s.direction.y) || !Finite(s.direction.z))
                    throw new ArgumentException("Invalid runtime direction");
                if(!Finite(s.directionTolerance) || s.directionTolerance < 0 || s.directionTolerance > 180)
                    throw new ArgumentException("Invalid runtime direction tolerance");
                if(s.alternatives != null &&
                   (s.alternatives.Length > 32 || s.alternatives.Any(string.IsNullOrWhiteSpace)))
                    throw new ArgumentException("Invalid runtime alternatives");
                string normalizedKind = (s.kind ?? "").Trim();
                if(string.Equals(normalizedKind, "rotation", StringComparison.OrdinalIgnoreCase))
                {
                    string mode = string.IsNullOrWhiteSpace(s.mode) ? "local" : s.mode.Trim().ToLowerInvariant();
                    if(!RotationModes.Contains(mode, StringComparer.Ordinal))
                        throw new ArgumentException("Invalid runtime rotation mode");
                }
                string baseline = string.IsNullOrWhiteSpace(s.baseline) ? "phase" : s.baseline.Trim().ToLowerInvariant();
                if(baseline != "phase" && baseline != "sequence")
                    throw new ArgumentException("Invalid runtime baseline");
                if(string.Equals(normalizedKind, "measurement", StringComparison.OrdinalIgnoreCase))
                    ValidateMeasurementStep(s);
                if(string.Equals(normalizedKind, "propertyChange", StringComparison.OrdinalIgnoreCase))
                    ValidatePropertyChangeStep(s);
                if(string.Equals(normalizedKind, "cameraMovement", StringComparison.OrdinalIgnoreCase))
                {
                    string cameraMode = string.IsNullOrWhiteSpace(s.mode) ? "forward" : s.mode.Trim().ToLowerInvariant();
                    if(cameraMode != "forward" && cameraMode != "back" && cameraMode != "backward" && cameraMode != "right" &&
                       cameraMode != "left" && cameraMode != "up" && cameraMode != "down" &&
                       cameraMode != "forwardright" && cameraMode != "forwardleft" && cameraMode != "backright" && cameraMode != "backleft" &&
                       cameraMode != "backwardright" && cameraMode != "backwardleft")
                        throw new ArgumentException("Invalid runtime camera movement mode");
                }
            }
        }
        private static readonly string[] ComparisonOperators = {"gt", ">", "ge", "gte", ">=", "lt", "<", "le", "lte", "<=", "eq", "==", "ne", "!=", "between"};
        private static string NormalizeComparison(string value)
        {
            string c = string.IsNullOrWhiteSpace(value) ? "ge" : value.Trim().ToLowerInvariant();
            if(c == ">") c = "gt";
            if(c == ">=") c = "ge";
            if(c == "<") c = "lt";
            if(c == "<=") c = "le";
            if(c == "==") c = "eq";
            if(c == "!=") c = "ne";
            if(c == "gte") c = "ge";
            if(c == "lte") c = "le";
            if(!ComparisonOperators.Contains(c)) throw new ArgumentException("Invalid runtime measurement comparison: " + value);
            return c;
        }
        private static float ParseNumber(string text, string error)
        {
            if(string.IsNullOrWhiteSpace(text)) throw new ArgumentException(error);
            if(!float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
               !Finite(value)) throw new ArgumentException(error);
            return value;
        }
        private static void ValidateMeasurementStep(Step s)
        {
            if(string.IsNullOrWhiteSpace(s.measurement)) throw new ArgumentException("Measurement kind is required");
            string op = NormalizeComparison(s.comparison);
            if(op == "between")
            {
                float upper = ParseNumber(s.expected, "Invalid runtime measurement expected value");
                if(s.distance > upper) throw new ArgumentException("Invalid runtime measurement range");
            }
            else ParseNumber(s.expected, "Invalid runtime measurement expected value");
        }
        private static readonly string[] PropertyChangedTokens = {"changed", "any", "anychange", "different", "moved"};
        private static readonly string[] PropertyUnchangedTokens = {"unchanged", "still", "same", "notchanged", "nochange"};
        private static bool TryPropertyToken(string expected, out bool wantsChanged)
        {
            string normalized = (expected ?? "").Trim().ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
            if(PropertyChangedTokens.Contains(normalized, StringComparer.Ordinal)) { wantsChanged = true; return true; }
            if(PropertyUnchangedTokens.Contains(normalized, StringComparer.Ordinal)) { wantsChanged = false; return true; }
            wantsChanged = true;
            return false;
        }
        private static void ValidatePropertyChangeStep(Step s)
        {
            if(string.IsNullOrWhiteSpace(s.component)) throw new ArgumentException("Component is required for propertyChange checks.");
            if(string.IsNullOrWhiteSpace(s.property)) throw new ArgumentException("Property is required for propertyChange checks.");
            string expected = (s.expected ?? "").Trim();
            if(expected.Length == 0) throw new ArgumentException("Expected value is required for propertyChange checks.");
            if(TryPropertyToken(expected, out _)) return;
            string op = NormalizeComparison(string.IsNullOrWhiteSpace(s.comparison) ? "eq" : s.comparison);
            float lower = ParseNumber(s.expected, "Invalid propertyChange expected value");
            if(op == "between" && s.distance < lower) throw new ArgumentException("Invalid propertyChange range");
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static Check[] Evaluate(Step[] steps)
        {
            Validate(steps);
            return steps.Select(s => Evaluate(s, (Context)null)).ToArray();
        }
        public static Check[] Evaluate(Step[] steps, Func<GameObject, Vector3?> baseline)
        {
            Validate(steps);
            return steps.Select(s => Evaluate(s, baseline)).ToArray();
        }
        public static Check[] Evaluate(Step[] steps, Context context)
        {
            Validate(steps);
            return steps.Select(s => Evaluate(s, context)).ToArray();
        }
        public static Check Evaluate(Step s) => Evaluate(s, (Context)null);
        public static Check Evaluate(Step s, Func<GameObject, Vector3?> baseline) =>
            Evaluate(s, new Context {Position = baseline, SequencePosition = baseline});
        public static Check Evaluate(Step s, Context context)
        {
            return Complete(s, EvaluateCore(s, context));
        }
        private static Check Complete(Step s, Check check)
        {
            if(s == null || check == null) return check;
            string written = (s.kind ?? "").Trim().ToLowerInvariant();
            check.kind = string.IsNullOrWhiteSpace(written) ? "" : written;
            check.property = !string.IsNullOrWhiteSpace(s.property) ? s.property :
                ((check.kind.StartsWith("projectsetting", StringComparison.Ordinal) || check.kind.StartsWith("performance", StringComparison.Ordinal)) ? (s.target ?? "") : check.kind);
            if(!string.IsNullOrWhiteSpace(s.component)) check.component = s.component;
            else if(check.kind.StartsWith("projectsetting", StringComparison.Ordinal)) check.component = "ProjectSettings";
            else if(check.kind.StartsWith("performance", StringComparison.Ordinal)) check.component = "RuntimePerformance";
            else
            if(check.kind == "movement" || check.kind == "position" || check.kind == "rotation" ||
                check.kind == "scale" || check.kind == "facing" || check.kind == "cameramovement") check.component = "Transform";
            else if(check.kind == "grounded" || check.kind == "trigger") check.component = "Collider";
            else if(check.kind == "propertychange") check.component = "SerializedProperty";
            else if(check.kind == "navigation" || check.kind == "waiting") check.component = "NavMeshAgent";
            else if(check.kind == "measurement") check.component = "RuntimeMeasurements";
            else if(check.kind == "cursorlock" || check.kind == "cursorvisible" || check.kind == "applicationfocus" || check.kind == "gameviewfocus") check.component = "InputSystem/Editor focus";
            else check.component = "RuntimeChecks";
            return check;
        }
        private static Check EvaluateCore(Step s, Context context)
        {
            if(s == null) return new Check {
                label = "Invalid check", detail = "Missing runtime assertion",
                explanation = "Missing runtime assertion", explanationBasis = "measured"
            };
            string written = (s.kind ?? "").Trim();
            string kind = Kinds.FirstOrDefault(k =>
                string.Equals(k, written, StringComparison.OrdinalIgnoreCase));
            string label = string.IsNullOrWhiteSpace(s.label) ? (s.kind + " " + s.target).Trim() : s.label;
            try
            {
                if(s.manual) return Result(label, false, "Manual checks are not automated runtime assertions.", s.target);
                if(!Finite(s.tolerance) || s.tolerance < 0 || s.tolerance > 10000)
                    return Result(label, false, "Invalid tolerance.", s.target);
                if(!Finite(s.distance) || s.distance < 0 || s.distance > 10000)
                    return Result(label, false, "Invalid distance.", s.target);
                if(!Finite(s.maxDistance) || s.maxDistance < 0 || s.maxDistance > 10000)
                    return Result(label, false, "Invalid maximum distance.", s.target);
                if(!Finite(s.vector.x) || !Finite(s.vector.y) || !Finite(s.vector.z))
                    return Result(label, false, "Invalid vector.", s.target);
                if(!Finite(s.direction.x) || !Finite(s.direction.y) || !Finite(s.direction.z))
                    return Result(label, false, "Invalid direction.", s.target);
                if(!Finite(s.directionTolerance) || s.directionTolerance < 0 || s.directionTolerance > 180)
                    return Result(label, false, "Invalid direction tolerance.", s.target);
                if(s.alternatives != null &&
                   (s.alternatives.Length > 32 || s.alternatives.Any(string.IsNullOrWhiteSpace)))
                    return Result(label, false, "Invalid alternatives.", s.target);
                string baselineMode = string.IsNullOrWhiteSpace(s.baseline) ? "phase" : s.baseline.Trim().ToLowerInvariant();
                if(baselineMode != "phase" && baselineMode != "sequence")
                    return Result(label, false, "Invalid runtime baseline.", s.target);
                if(kind == "measurement")
                {
                    try { ValidateMeasurementStep(s); }
                    catch(ArgumentException e) { return Result(label, false, e.Message, s.target); }
                }
                if(kind == "propertyChange")
                {
                    try { ValidatePropertyChangeStep(s); }
                    catch(ArgumentException e) { return Result(label, false, e.Message, s.target); }
                }
                string rotationMode = string.IsNullOrWhiteSpace(s.mode) ? "local" : s.mode.Trim().ToLowerInvariant();
                if(kind == "rotation" && !RotationModes.Contains(rotationMode, StringComparer.Ordinal))
                    return Result(label, false, "Invalid runtime rotation mode.", s.target);
                switch(kind)
                {
                    case "grounded":
                        return Grounded(label, s, context);
                    case "navigation":
                        return Navigation(label, s);
                    case "waiting":
                        return Waiting(label, s);
                    case "movement":
                        return Movement(label, s, context, baselineMode);
                    case "propertyChange":
                        return PropertyChange(label, s, context, baselineMode);
                    case "measurement":
                        return Measurement(label, s, context);
                    case "rotation":
                        return Rotation(label, s, context, baselineMode, rotationMode);
                    case "cursorLock":
                    return FocusState(label, s, "cursorLock");
                case "cursorVisible":
                    return FocusState(label, s, "cursorVisible");
                case "applicationFocus":
                    return FocusState(label, s, "applicationFocus");
                case "gameViewFocus":
                    return FocusState(label, s, "gameViewFocus");
                case "performance":
            case "performanceAtLeast":
            case "performanceAtMost":
            case "performanceEquals":
                return Performance(label, s);
            case "projectSetting":
            case "projectSettingAtLeast":
            case "projectSettingAtMost":
                return ProjectSetting(label, s);
                case "cameraMovement":
                return CameraMovement(label, s, context, baselineMode);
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
                        return Result(label, false, "Unsupported runtime assertion kind: " + s.kind, s.target);
                }
            }
            catch(Exception e)
            {
                return Result(label, false, e.Message, s.target);
            }
        }

        private static Check FocusState(string label, Step s, string kind)
        {
            if(!bool.TryParse((s.expected ?? "").Trim(), out bool expected))
                return Result(label, false, "Expected true or false.", s.target ?? "", s.expected, "", null, "bool", "Cursor and focus assertions require a boolean expected value.");
            bool actual;
            string detail;
            string cause = null;
            if(kind == "cursorLock")
            {
                actual = Cursor.lockState == CursorLockMode.Locked;
                detail = "Cursor lock state=" + Cursor.lockState + " (locked=" + actual.ToString().ToLowerInvariant() + ")";
                if(actual != expected) cause = "Cursor lock state differs from the expected value; gameplay or Editor focus may have changed it.";
            }
            else if(kind == "cursorVisible")
            {
                actual = Cursor.visible;
                detail = "Cursor.visible=" + actual.ToString().ToLowerInvariant();
                if(actual != expected) cause = "Cursor visibility differs from the expected value; check gameplay code and Editor focus.";
            }
            else if(kind == "applicationFocus")
            {
                actual = Application.isFocused;
                detail = "Application.isFocused=" + actual.ToString().ToLowerInvariant();
                if(actual != expected) cause = "Application focus is controlled by the OS and Editor window; verify focus or expected value.";
            }
            else
            {
                var window = UnityEditor.EditorWindow.focusedWindow;
                actual = window != null && window.GetType().Name == "GameView";
                detail = "GameView focused=" + actual.ToString().ToLowerInvariant() +
                    " (focusedWindow=" + (window != null ? window.GetType().Name : "none") + ")";
                if(actual != expected) cause = "Game view focus is external to gameplay; confirm the Editor window before asserting.";
            }
            return Result(label, actual == expected, detail, s.target ?? "", expected.ToString().ToLowerInvariant(),
                actual.ToString().ToLowerInvariant(), s.tolerance, "bool", actual != expected ? cause : null);
        }
        private static Check Grounded(string label, Step s, Context context)
        {
            var go = Resolve(s.target);
            if(context?.Grounded != null)
            {
                bool? observed = context.Grounded(go);
                if(observed.HasValue)
                {
                    if(!bool.TryParse(s.expected, out bool expectedObserved))
                        return Result(label, false, "Expected true or false.", s.target, s.expected,
                            observed.Value.ToString().ToLowerInvariant(), null, "bool");
                    if(!go.activeInHierarchy)
                        return Result(label, false, go.name + " is inactive.", s.target,
                            expectedObserved.ToString().ToLowerInvariant(), "inactive", null, "bool",
                            "The target GameObject is inactive.");
                    bool groundedObserved = observed.Value;
                    return Result(label, groundedObserved == expectedObserved,
                        $"{s.target} observed grounded={groundedObserved}", s.target,
                        expectedObserved.ToString().ToLowerInvariant(), groundedObserved.ToString().ToLowerInvariant(),
                        s.tolerance, "bool",
                        groundedObserved != expectedObserved ?
                            "The observed grounding state differs from expected." : null);
                }
            }
            var cc = go.GetComponent<CharacterController>();
            if(!cc) return Result(label, false, "Missing CharacterController on " + s.target, s.target,
                s.expected, "missing", null, "bool",
                "The target has no CharacterController for grounded checks.");
            if(!bool.TryParse(s.expected, out bool expectedGround))
                return Result(label, false, "Expected true or false.", s.target, s.expected, cc.isGrounded.ToString(), null, "bool");
            if(!go.activeInHierarchy || !cc.enabled)
                return Result(label, false, s.target + " CharacterController is inactive.", s.target,
                    expectedGround.ToString(), "inactive", null, "bool",
                    "The CharacterController is disabled or its GameObject is inactive.");
            bool grounded = cc.isGrounded;
            return Result(label, grounded == expectedGround, $"{s.target} grounded={grounded}", s.target,
                expectedGround.ToString().ToLowerInvariant(), grounded.ToString().ToLowerInvariant(), s.tolerance, "bool",
                !(grounded == expectedGround) ? "The CharacterController's measured grounding state differs from expected." : null);
        }

        private static Check Waiting(string label, Step s)
        {
            var go = Resolve(s.target);
            var agent = go.GetComponent<NavMeshAgent>();
            if(!agent) return Result(label, false, "Missing NavMeshAgent on " + s.target, s.target,
                s.expected, "missing", null, "bool",
                "The target has no NavMeshAgent for waiting checks.");
            if(!bool.TryParse(s.expected, out bool expectedStop))
                return Result(label, false, "Expected true or false.", s.target, s.expected, agent.isStopped.ToString(), null, "bool");
            bool valid = agent.isActiveAndEnabled && agent.isOnNavMesh;
            string detail = valid
                ? $"{s.target} onNavMesh={agent.isOnNavMesh} stopped={agent.isStopped}"
                : $"{s.target} active={agent.isActiveAndEnabled} onNavMesh={agent.isOnNavMesh}";
            bool passed = valid && agent.isStopped == expectedStop;
            string cause = null;
            if(!passed)
                cause = !valid
                    ? "The NavMeshAgent is disabled or is not positioned on the NavMesh."
                    : "The NavMeshAgent's measured stopped state differs from expected.";
            return Result(label, passed, detail, s.target,
                expectedStop.ToString().ToLowerInvariant(),
                valid ? agent.isStopped.ToString().ToLowerInvariant() : "unavailable",
                s.tolerance, "bool", cause);
        }

        private static Check Navigation(string label, Step s)
        {
            var go = Resolve(s.target);
            var agent = go.GetComponent<NavMeshAgent>();
            if(!agent) return Result(label, false, "Missing NavMeshAgent on " + s.target, s.target,
                s.expected, "missing", null, "",
                "The target has no NavMeshAgent for navigation checks.");
            bool valid = agent.isActiveAndEnabled && agent.isOnNavMesh;
            string detail = valid
                ? $"{s.target} onNavMesh={agent.isOnNavMesh} pending={agent.pathPending} hasPath={agent.hasPath} status={agent.pathStatus} stopped={agent.isStopped} remaining={agent.remainingDistance:F2}"
                : $"{s.target} active={agent.isActiveAndEnabled} onNavMesh={agent.isOnNavMesh}";
            string actual = valid
                ? $"onNavMesh={agent.isOnNavMesh} pending={agent.pathPending} hasPath={agent.hasPath} status={agent.pathStatus} stopped={agent.isStopped} remaining={agent.remainingDistance:F2}"
                : $"active={agent.isActiveAndEnabled} onNavMesh={agent.isOnNavMesh}";
            string cause = null;
            if(bool.TryParse(s.expected, out bool expected))
            {
                bool usable = valid && !agent.pathPending &&
                    (!agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathComplete);
                bool passed = expected ? usable : !valid;
                if(!passed) cause = "The NavMeshAgent's path usability does not match the expected boolean.";
                return Result(label, passed, detail, s.target, expected.ToString().ToLowerInvariant(), actual,
                    s.tolerance, "path", cause);
            }
            if(string.IsNullOrWhiteSpace(s.expected) && s.distance <= 0)
            {
                bool usable = valid && !agent.pathPending &&
                    (!agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathComplete);
                return Result(label, usable, detail, s.target, "usable", actual, s.tolerance, "path",
                    usable ? null : "The NavMeshAgent does not have a complete usable path.");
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
                            "Expected true, false or a navigation state such as onNavMesh, moving, stopped, complete, partial or reached.",
                            s.target, s.expected, actual, s.tolerance, "path");
                }
                return Result(label, ok, detail, s.target, state, actual, s.tolerance, "path",
                    ok ? null : "The NavMeshAgent's measured path state does not match the expected state.");
            }
            if(limit < 0 || !Finite(limit))
                return Result(label, false, "Invalid navigation distance.", s.target, s.expected, actual, s.tolerance, "m");
            bool within = valid && agent.hasPath && !agent.pathPending &&
                !float.IsInfinity(agent.remainingDistance) &&
                agent.remainingDistance <= limit + s.tolerance;
            string remaining = valid && !float.IsInfinity(agent.remainingDistance)
                ? agent.remainingDistance.ToString("F2", CultureInfo.InvariantCulture) : "unavailable";
            return Result(label, within, detail + " maximum=" + limit.ToString("F2", CultureInfo.InvariantCulture),
                s.target, "<= " + limit.ToString("F2", CultureInfo.InvariantCulture) + " m", remaining + " m",
                s.tolerance, "m",
                within ? null : "The agent's measured remaining path distance exceeds the allowed distance.");
        }
        private static bool TryDistance(string state, out float distance) =>
            float.TryParse(state, NumberStyles.Float, CultureInfo.InvariantCulture, out distance);

        private static Check Movement(string label, Step s, Context context, string baselineMode)
        {
            var go = Resolve(s.target);
            if(!go.activeInHierarchy)
                return Result(label, false, s.target + " is inactive.", s.target);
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
                    return Result(label, false, "Expected a positive movement distance.", s.target);
                if(s.maxDistance > 0 && s.maxDistance < minimum)
                    return Result(label, false, "Maximum movement is below the minimum movement distance.", s.target);
            }
            else if(s.distance > 0)
                return Result(label, false, "A stayed check cannot also require a positive movement distance.", s.target);
            Vector3 start;
            if(s.vector != Vector3.zero) start = s.vector;
            else
            {
                Vector3? captured = BaselinePosition(go, context, baselineMode);
                if(!captured.HasValue)
                    return Result(label, false,
                        "Movement requires a phase/sequence baseline or explicit start vector.", s.target);
                start = captured.Value;
            }
            Vector3 delta = go.transform.position - start;
            float moved = Vector3.Distance(go.transform.position, start);
            bool hasDirection = s.direction.sqrMagnitude > 0.0000001f;
            float directionAngle = 0f;
            bool directionPass = true;
            if(hasDirection)
            {
                if(moved <= .0001f)
                {
                    directionPass = false;
                    directionAngle = 180f;
                }
                else
                {
                    directionAngle = Vector3.Angle(delta, s.direction);
                    directionPass = directionAngle <= s.directionTolerance;
                }
            }
            string directionText = hasDirection
                ? $"; direction error {directionAngle:F2} deg (tolerance {s.directionTolerance:F2} deg)"
                : "";
            if(stayed)
            {
                float allowed = s.maxDistance > 0 ? s.maxDistance : s.tolerance;
                bool passed = moved <= allowed;
                string cause = passed ? null : "The object moved farther than the allowed stationary tolerance.";
                return Result(label, passed,
                    $"{s.target} moved {moved:F3} m, expected at most {allowed:F3} m" + directionText,
                    s.target, "<= " + allowed.ToString("F3", CultureInfo.InvariantCulture) + " m",
                    moved.ToString("F3", CultureInfo.InvariantCulture) + " m", s.tolerance, "m", cause);
            }
            float slack = Mathf.Clamp(s.tolerance, 0, minimum);
            string detail = $"{s.target} moved {moved:F3} m, expected at least {minimum:F3} m";
            bool ok = moved > .0001f && moved + slack >= minimum;
            string likely = null;
            if(!ok)
                likely = moved <= .0001f
                    ? "The object did not move from its starting position."
                    : "The object's measured displacement was below the minimum movement distance.";
            if(s.maxDistance > 0)
            {
                bool withinMaximum = moved <= s.maxDistance + slack;
                if(!withinMaximum && likely == null)
                    likely = "The object's measured displacement exceeded the allowed maximum distance.";
                ok &= withinMaximum;
                detail += $" and at most {s.maxDistance:F3} m";
            }
            if(hasDirection)
            {
                detail += directionText;
                if(!directionPass && likely == null)
                    likely = "The object's measured movement direction differed from the expected direction.";
                ok &= directionPass;
            }
            string expectedText = ">= " + minimum.ToString("F3", CultureInfo.InvariantCulture) + " m";
            if(s.maxDistance > 0) expectedText += " and <= " + s.maxDistance.ToString("F3", CultureInfo.InvariantCulture) + " m";
            if(hasDirection)
                expectedText += "; direction " + s.direction.x.ToString("F3", CultureInfo.InvariantCulture) + "," +
                    s.direction.y.ToString("F3", CultureInfo.InvariantCulture) + "," +
                    s.direction.z.ToString("F3", CultureInfo.InvariantCulture) + " +/- " +
                    s.directionTolerance.ToString("F2", CultureInfo.InvariantCulture) + " deg";
            string actualText = moved.ToString("F3", CultureInfo.InvariantCulture) + " m";
            if(hasDirection) actualText += "; direction error " + directionAngle.ToString("F2", CultureInfo.InvariantCulture) + " deg";
            return Result(label, ok, detail, s.target, expectedText, actualText, s.tolerance, "m", likely);
        }

        private static Vector3? BaselinePosition(GameObject go, Context context, string baselineMode)
        {
            if(baselineMode == "sequence")
                return context?.SequencePosition != null ? context.SequencePosition(go) : null;
            if(context?.Position != null)
            {
                Vector3? phase = context.Position(go);
                if(phase.HasValue) return phase;
            }
            return context?.SequencePosition != null ? context.SequencePosition(go) : null;
        }

        private static Quaternion? BaselineRotation(GameObject go, Context context, string baselineMode)
        {
            if(baselineMode == "sequence")
                return context?.SequenceRotation != null ? context.SequenceRotation(go) : null;
            if(context?.Rotation != null)
            {
                Quaternion? phase = context.Rotation(go);
                if(phase.HasValue) return phase;
            }
            return context?.SequenceRotation != null ? context.SequenceRotation(go) : null;
        }

        private static Check Rotation(string label, Step s, Context context, string baselineMode, string mode)
        {
            var go = Resolve(s.target);
            if(!go.activeInHierarchy)
                return Result(label, false, s.target + " is inactive.", s.target);
            float tolerance = s.tolerance;
            string expectedText, actualText;
            bool passed;
            string detail;
            string likely = null;
            if(mode == "yaw" || mode == "pitch" || mode == "roll")
            {
                Vector3 euler = go.transform.eulerAngles;
                float actualAngle = mode == "yaw" ? euler.y : mode == "pitch" ? euler.x : euler.z;
                float desired;
                if(!float.TryParse(s.expected, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out desired))
                    desired = mode == "yaw" ? s.vector.y : mode == "pitch" ? s.vector.x : s.vector.z;
                float error = Mathf.Abs(Mathf.DeltaAngle(actualAngle, desired));
                bool ok = error <= tolerance;
                string textExpected = mode + "=" + desired.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                string textActual = mode + "=" + actualAngle.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                    " (error " + error.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " deg)";
                return Result(label, ok, go.name + " " + mode + " rotation error " +
                    error.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " deg", go.name,
                    textExpected, textActual, tolerance, "degrees", ok ? null :
                    "Rotation about " + mode + " differs from expected; check the transform or camera rig.");
            }
            if(mode == "local" || mode == "world")
            {
                Quaternion target = Quaternion.Euler(s.vector);
                Quaternion current = mode == "world" ? go.transform.rotation : go.transform.localRotation;
                float error = Quaternion.Angle(current, target);
                passed = error <= tolerance;
                expectedText = mode + " Euler " + VectorText(s.vector);
                actualText = mode + " Euler " + VectorText(mode == "world" ? go.transform.eulerAngles : go.transform.localEulerAngles) +
                    " (error " + error.ToString("F2", CultureInfo.InvariantCulture) + " deg)";
                detail = $"{s.target} {mode} rotation error {error:F2} deg (expected {expectedText}, tolerance {tolerance:F2} deg)";
                if(!passed) likely = "The object's measured " + mode + " rotation differs from the expected orientation.";
            }
            else if(mode == "delta")
            {
                Quaternion? start = BaselineRotation(go, context, baselineMode);
                if(!start.HasValue)
                    return Result(label, false,
                        "Rotation delta requires a phase/sequence rotation baseline.", s.target);
                float angle = Quaternion.Angle(start.Value, go.transform.rotation);
                string expected = (s.expected ?? "").Trim();
                string normalized = expected.ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
                actualText = angle.ToString("F2", CultureInfo.InvariantCulture) + " deg";
                if(RotationChanged.Contains(normalized, StringComparer.Ordinal) || string.IsNullOrEmpty(normalized))
                {
                    float minimum = Mathf.Max(tolerance, .0001f);
                    passed = angle > minimum;
                    expectedText = "rotated more than " + minimum.ToString("F2", CultureInfo.InvariantCulture) + " deg";
                    if(!passed) likely = "The object did not rotate measurably from its phase/sequence baseline.";
                }
                else if(RotationStayed.Contains(normalized, StringComparer.Ordinal))
                {
                    passed = angle <= tolerance;
                    expectedText = "<= " + tolerance.ToString("F2", CultureInfo.InvariantCulture) + " deg";
                    if(!passed) likely = "The object rotated farther than the allowed stationary tolerance.";
                }
                else if(float.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out float desired))
                {
                    passed = Mathf.Abs(angle - desired) <= tolerance;
                    expectedText = desired.ToString("F2", CultureInfo.InvariantCulture) + " deg";
                    if(!passed) likely = "The object's measured angular displacement differs from the expected rotation.";
                }
                else
                {
                    return Result(label, false,
                        "Expected numeric rotation degrees, changed/moved/rotated, or still/none.", s.target,
                        s.expected, actualText, tolerance, "degrees");
                }
                detail = $"{s.target} rotated {angle:F2} deg from {baselineMode} baseline, expected {expectedText} (tolerance {tolerance:F2} deg)";
            }
            else if(mode == "facing")
            {
                Vector3 direction;
                if(!string.IsNullOrWhiteSpace(s.relativeTo))
                {
                    var target = Resolve(s.relativeTo);
                    direction = target.transform.position - go.transform.position;
                    if(direction.sqrMagnitude <= .0000001f)
                        return Result(label, false, "Facing target is at the same position.", s.target,
                            s.relativeTo, "same position", tolerance, "degrees");
                    expectedText = "face " + s.relativeTo + " (" + VectorText(direction) + ")";
                }
                else if(s.vector.sqrMagnitude > 0.0000001f)
                {
                    direction = s.vector;
                    expectedText = "direction " + VectorText(s.vector);
                }
                else if(!string.IsNullOrWhiteSpace(s.expected))
                {
                    GameObject target = null;
                    try { target = Resolve(s.expected); } catch { }
                    if(target != null)
                    {
                        direction = target.transform.position - go.transform.position;
                        expectedText = "face " + s.expected + " (" + VectorText(direction) + ")";
                    }
                    else if(TryParseVector(s.expected, out var parsed) && parsed.sqrMagnitude > .0000001f)
                    {
                        direction = parsed;
                        expectedText = "direction " + VectorText(parsed);
                    }
                    else
                        return Result(label, false,
                            "Facing requires a nonzero direction vector, a target in relativeTo, or an existing target/vector in expected.",
                            s.target, s.expected, VectorText(go.transform.forward), tolerance, "degrees");
                    if(direction.sqrMagnitude <= .0000001f)
                        return Result(label, false, "Facing target is at the same position.", s.target,
                            s.expected, "same position", tolerance, "degrees");
                }
                else
                    return Result(label, false,
                        "Facing requires a nonzero direction vector or a target object.", s.target);
                Vector3 forward = go.transform.forward;
                float error = Vector3.Angle(forward, direction);
                passed = error <= tolerance;
                actualText = "forward " + VectorText(forward) + " (error " + error.ToString("F2", CultureInfo.InvariantCulture) + " deg)";
                detail = $"{s.target} facing error {error:F2} deg, expected {expectedText} (tolerance {tolerance:F2} deg)";
                if(!passed) likely = "The object's forward direction differs from the expected facing direction.";
            }
            else // relative
            {
                if(string.IsNullOrWhiteSpace(s.relativeTo))
                    return Result(label, false, "Relative rotation requires relativeTo naming another scene object.", s.target);
                var reference = Resolve(s.relativeTo);
                Quaternion relative = Quaternion.Inverse(reference.transform.rotation) * go.transform.rotation;
                Quaternion desired = Quaternion.Euler(s.vector);
                float error = Quaternion.Angle(relative, desired);
                passed = error <= tolerance;
                expectedText = "relative Euler " + VectorText(s.vector) + " to " + s.relativeTo;
                actualText = "relative Euler " + VectorText(relative.eulerAngles) + " (error " +
                    error.ToString("F2", CultureInfo.InvariantCulture) + " deg)";
                detail = $"{s.target} relative to {s.relativeTo} rotation error {error:F2} deg (tolerance {tolerance:F2} deg)";
                if(!passed) likely = "The object's measured orientation relative to " + s.relativeTo + " differs from expected.";
            }
            return Result(label, passed, detail, s.target, expectedText, actualText, tolerance, "degrees", likely);
        }

        private static bool TryParseVector(string text, out Vector3 vector)
        {
            vector = Vector3.zero;
            if(string.IsNullOrWhiteSpace(text)) return false;
            string[] parts = text.Trim().Trim('(', ')').Split(',');
            if(parts.Length != 3) return false;
            if(!float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
               !float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float y) ||
               !float.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                return false;
            if(!Finite(x) || !Finite(y) || !Finite(z)) return false;
            vector = new Vector3(x, y, z);
            return true;
        }

        private static string VectorText(Vector3 v) =>
            v.x.ToString("F2", CultureInfo.InvariantCulture) + "," +
            v.y.ToString("F2", CultureInfo.InvariantCulture) + "," +
            v.z.ToString("F2", CultureInfo.InvariantCulture);

        private static Check Measurement(string label, Step s, Context context)
        {
            string kind = (s.measurement ?? "").Trim();
            string op = NormalizeComparison(s.comparison);
            float upper = ParseNumber(s.expected, "Invalid runtime measurement expected value");
            string expectedText = op == "between" ? (s.distance.ToString("0.###", CultureInfo.InvariantCulture) + ".." +
                upper.ToString("0.###", CultureInfo.InvariantCulture)) : op + " " + upper.ToString("0.###", CultureInfo.InvariantCulture);
            var results = context?.Measurements;
            if(results == null || results.Length == 0)
                return Result(label, false, "No runtime measurements are available for " + kind + ".", s.target,
                    expectedText, "", s.tolerance, "", "Add the required measurement configuration to the sequence.");
            var result = results.FirstOrDefault(r => r != null &&
                string.Equals(r.kind, kind, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(s.target) || string.Equals(r.target, s.target, StringComparison.OrdinalIgnoreCase)));
            if(result == null)
                return Result(label, false, "No runtime measurement matched " + kind + " for " + (s.target ?? "any target") + ".",
                    s.target, expectedText, "", s.tolerance, "", "Check the measurement kind and target.");
            string metric = string.IsNullOrWhiteSpace(s.metric) ? DefaultMetric(kind) : s.metric.Trim();
            if(!TryMetric(result, metric, out float actual, out string unit))
                return Result(label, false, "Unsupported measurement metric " + metric + " for " + kind + ".", s.target,
                    expectedText, "", s.tolerance, result.unit ?? "", "Use a supported metric name for " + kind + ".");
            string actualText = actual.ToString("F4", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);
            if(!result.valid)
            {
                string reason = string.IsNullOrWhiteSpace(result.reason) ? (result.error ?? "measurement was not valid") : result.reason;
                return Result(label, false, "Measurement " + kind + " was " + (result.status ?? "invalid") + ": " + reason + ".",
                    s.target, expectedText, actualText, s.tolerance, unit, null);
            }
            float slack = Mathf.Max(0f, s.tolerance);
            bool passed;
            switch(op)
            {
                case "gt": passed = actual + slack > upper; break;
                case "ge": passed = actual + slack >= upper; break;
                case "lt": passed = actual - slack < upper; break;
                case "le": passed = actual - slack <= upper; break;
                case "eq": passed = Mathf.Abs(actual - upper) <= slack; break;
                case "ne": passed = Mathf.Abs(actual - upper) > slack; break;
                default: passed = actual >= s.distance - slack && actual <= upper + slack; break;
            }
            string detail = "Measured " + kind + "." + metric + " = " + actualText + ", expected " + expectedText +
                (string.IsNullOrEmpty(unit) ? "" : " " + unit) + " (tolerance " + slack.ToString("0.###", CultureInfo.InvariantCulture) + ").";
            if(passed) return Result(label, true, detail, s.target, expectedText, actualText, s.tolerance, unit);
            return Result(label, false, detail, s.target, expectedText, actualText, s.tolerance, unit,
                null);
        }
        private static string DefaultMetric(string kind)
        {
            switch((kind ?? "").Trim().ToLowerInvariant())
            {
                case "landingtime": return "landingTime";
                case "grounding":
                case "groundedtransitions": return "transitions";
                case "speed":
                case "velocity":
                case "peakheight":
                case "jumpheight": return "maximum";
                case "rotation": return "netRotation";
                default: return "last";
            }
        }
        private static readonly string[] SessionMetrics = {
            "samplecount", "framecount", "actualduration", "simulatedduration", "realduration",
            "minimuminterval", "maximuminterval", "averageinterval"
        };
        private static readonly string[] GenericMetrics = {
            "minimum", "maximum", "peak", "average", "avg", "first", "last", "final"
        };
        private static bool IsMetricSupported(string kind, string key)
        {
            if(SessionMetrics.Contains(key, StringComparer.Ordinal)) return true;
            bool generic = GenericMetrics.Contains(key, StringComparer.Ordinal);
            switch(kind)
            {
                case "displacement":
                    return generic;
                case "speed":
                case "velocity":
                    return generic || key == "speedhorizontalmaximum" || key == "horizontal" ||
                        key == "speedverticalmaximum" || key == "vertical" ||
                        key == "speedtotalmaximum" || key == "total";
                case "rotation":
                    return generic || key == "cumulativerotation" || key == "cumulative" ||
                        key == "netrotation" || key == "net";
                case "peakheight":
                case "jumpheight":
                    return generic || key == "landingtime" || key == "airtime" || key == "takeofftime";
                case "landingtime":
                    // Adapter populates maximum/peak from landing time; minimum/average/first/last are unrelated.
                    return key == "maximum" || key == "peak" ||
                        key == "landingtime" || key == "airtime" || key == "takeofftime";
                case "grounding":
                case "groundedtransitions":
                    // Adapter populates maximum/peak from transition count; generic statistics are unrelated.
                    return key == "maximum" || key == "peak" ||
                        key == "transitions" || key == "transitioncount";
                default:
                    return false;
            }
        }
        private static bool TryMetric(RuntimeMeasurements.Result r, string metric, out float value, out string unit)
        {
            string key = (metric ?? "").Trim().ToLowerInvariant();
            string kind = (r.kind ?? "").Trim().ToLowerInvariant();
            if(!IsMetricSupported(kind, key))
            {
                value = 0f; unit = "";
                return false;
            }
            unit = string.IsNullOrEmpty(r.unit) ? "" : r.unit;
            switch(key)
            {
                case "minimum": value = r.minimum; return true;
                case "maximum":
                case "peak": value = r.maximum; return true;
                case "average":
                case "avg": value = r.average; return true;
                case "first": value = r.first; return true;
                case "last":
                case "final": value = r.last; return true;
                case "landingtime":
                case "airtime": unit = "s"; value = key == "airtime" ? r.airTime : r.landingTime; return true;
                case "takeofftime": unit = "s"; value = r.takeoffTime; return true;
                case "transitions":
                case "transitioncount": unit = "transitions"; value = r.transitions; return true;
                case "samplecount": unit = "samples"; value = r.sampleCount; return true;
                case "framecount": unit = "frames"; value = r.frameCount; return true;
                case "cumulativerotation":
                case "cumulative": value = r.cumulativeRotation; return true;
                case "netrotation":
                case "net": value = r.netRotation; return true;
                case "speedhorizontalmaximum":
                case "horizontal": unit = "m/s"; value = r.speedHorizontalMaximum; return true;
                case "speedverticalmaximum":
                case "vertical": unit = "m/s"; value = r.speedVerticalMaximum; return true;
                case "speedtotalmaximum":
                case "total": unit = "m/s"; value = r.speedTotalMaximum; return true;
                case "actualduration": unit = "s"; value = r.actualDuration; return true;
                case "simulatedduration": unit = "s"; value = r.simulatedDuration; return true;
                case "realduration": unit = "s"; value = r.realDuration; return true;
                case "minimuminterval": unit = "s"; value = r.minimumInterval; return true;
                case "maximuminterval": unit = "s"; value = r.maximumInterval; return true;
                case "averageinterval": unit = "s"; value = r.averageInterval; return true;
                default: value = 0f; return false;
            }
        }
        private static Check Performance(string label, Step s)
        {
            string kind = (s.kind ?? "").Trim().ToLowerInvariant();
            string op = kind == "performanceatleast" ? "atLeast" : kind == "performanceatmost" ? "atMost" : kind == "performanceequals" ? "equals" :
                (s.comparison ?? "atLeast").Trim().ToLowerInvariant();
            if(op == "atleast" || op == "at-most" || op == "atmost") { }
            if(op == "atleast") op = "atLeast"; else if(op == "atmost" || op == "at-most") op = "atMost";
            else if(op == "equal" || op == "eq" || op == "exact") op = "equals";
            string metric = s.target ?? "";
            double actual, expected;
            string unit, info;
            if(!double.TryParse(s.expected, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out expected))
                return Result(label, false, "Performance threshold expected value is not numeric: " + (s.expected ?? "null"), metric, kind + " " + s.expected, "", s.tolerance, "", "Provide a numeric expected threshold in invariant culture.");
            if(!TutorPerformanceInspection.TryMetric(metric, out actual, out unit, out info))
                return Result(label, false, info, metric, op + " " + expected, "", s.tolerance, unit, "The performance metric is unknown or unsupported on this platform; inspect.performance lists available metrics.");
            bool passed;
            if(op == "atLeast") passed = actual >= expected - s.tolerance;
            else if(op == "atMost") passed = actual <= expected + s.tolerance;
            else if(op == "equals") passed = Math.Abs(actual - expected) <= Math.Max(s.tolerance, 0.0001f);
            else return Result(label, false, "Unknown performance comparison '" + op + "'; use atLeast, atMost or equals.", metric, op + " " + expected, "", s.tolerance, unit, "Use comparison atLeast, atMost or equals.");
            string actualText = actual.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);
            string expectedText = op + " " + expected.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);
            string detail = metric + " " + actualText + " expected " + expectedText + " (tolerance " + s.tolerance.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + "); " + info;
            string likely = passed ? null : "Performance metric " + metric + " did not satisfy " + expectedText + "; reproduce with inspect.performance and optimize the related subsystem before raising a threshold.";
            return Result(label, passed, detail, metric, expectedText, actualText, s.tolerance, unit, likely);
        }

        private static Check ProjectSetting(string label, Step s)
        {
            string actual, detail;
            bool passed;
            bool known = TutorProjectInspection.Evaluate(s.target, s.kind, s.expected, s.tolerance, out actual, out passed, out detail);
            if(!known) return Result(label, false, detail, s.target ?? "", s.kind + " " + s.expected, "", s.tolerance, "", "Check the project setting key; use inspect.settings for available keys and scopes.");
            string likely = passed ? null : "Project setting " + s.target + " does not satisfy " + s.kind + " expected " + s.expected + "; inspect scope/override source and change the project setting deliberately.";
            return Result(label, passed, detail, s.target ?? "", s.kind + " " + s.expected, actual, s.tolerance, "", likely);
        }
        private static Check CameraMovement(string label, Step s, Context context, string baselineMode)
        {
            var go = Resolve(s.target);
            if(!go.activeInHierarchy) return Result(label, false, go.name + " is inactive.", go.name);
            Vector3 start;
            if(s.vector.sqrMagnitude > 1e-7f) start = s.vector;
            else
            {
                var snapshot = BaselinePosition(go, context, baselineMode);
                if(!snapshot.HasValue) return Result(label, false, "Camera-relative movement requires a phase baseline or explicit start vector.", go.name);
                start = snapshot.Value;
            }
            GameObject reference = null;
            if(!string.IsNullOrWhiteSpace(s.reference))
            {
                try { reference = Resolve(s.reference); }
                catch(Exception e) { return Result(label, false, e.Message, go.name); }
            }
            else if(Camera.main != null) reference = Camera.main.gameObject;
            if(reference == null) return Result(label, false, "Camera-relative movement requires a reference camera/transform.", go.name);
            string mode = string.IsNullOrWhiteSpace(s.mode) ? "forward" : s.mode.Trim().ToLowerInvariant();
            Vector3 forward = reference.transform.forward, right = reference.transform.right;
            Vector3 axis = mode == "forward" ? forward :
                mode == "back" || mode == "backward" ? -forward :
                mode == "right" ? right :
                mode == "left" ? -right :
                mode == "up" ? reference.transform.up : mode == "down" ? -reference.transform.up :
                mode == "forwardright" ? (forward + right).normalized :
                mode == "forwardleft" ? (forward - right).normalized :
                mode == "backright" || mode == "backwardright" ? (-forward + right).normalized : (-forward - right).normalized;
            float minimum = s.distance > 0f ? s.distance : 0.1f;
            float parsed;
            if(float.TryParse(s.expected, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed) && parsed > 0f) minimum = parsed;
            if(minimum <= 0f || minimum > 10000f) return Result(label, false, "Camera-relative movement minimum must be positive and <=10000.", go.name);
            if(s.maxDistance > 0f && s.maxDistance < minimum) return Result(label, false, "Maximum movement must be >= minimum.", go.name);
            Vector3 delta = go.transform.position - start;
            float moved = delta.magnitude;
            float angle = moved > 1e-5f ? Vector3.Angle(delta, axis) : 180f;
            float slack = Mathf.Clamp(s.tolerance, 0f, minimum);
            bool directionOk = moved > 1e-5f && angle <= s.directionTolerance;
            bool distanceOk = moved + slack >= minimum && (s.maxDistance <= 0f || moved <= s.maxDistance + s.tolerance);
            string detail = go.name + " moved " + moved.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) +
                " m relative to " + reference.name + " " + mode + ", expected at least " +
                minimum.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " m" +
                (s.maxDistance > 0f ? " and at most " + s.maxDistance.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " m" : "") +
                " within " + s.directionTolerance.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " deg (angle " +
                angle.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " deg).";
            string likely = !directionOk ?
                "Movement is not aligned with the reference transform's " + mode + " axis; check camera-relative input mapping and camera transform." :
                (!distanceOk ? "Movement distance does not match the expected camera-relative amount." : null);
            return Result(label, directionOk && distanceOk, detail, go.name,
                mode + " >= " + minimum.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " m",
                moved.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " m at " +
                angle.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " deg", s.tolerance, "m", likely);
        }
        public static string PropertyBaselineKey(Step s)
        {
            if(s == null) throw new ArgumentException("Property change step is required.");
            var go = Resolve(s.target);
            if(!go.activeInHierarchy) throw new InvalidOperationException(go.name + " is inactive.");
            var component = ResolvePropertyComponent(s, go, out string error);
            if(component == null) throw new InvalidOperationException(error);
            if(string.IsNullOrWhiteSpace(s.property)) throw new ArgumentException("Property is required for propertyChange checks.");
            return go.GetInstanceID().ToString(CultureInfo.InvariantCulture) + "|" +
                component.GetType().FullName + "|" + s.property.Trim();
        }
        public static bool TryCaptureProperty(Step s, out string canonical, out string detail)
        {
            canonical = "";
            detail = "";
            try
            {
                if(s == null || string.IsNullOrWhiteSpace(s.target)) { detail = "Target is required for propertyChange checks."; return false; }
                var go = Resolve(s.target);
                if(!go.activeInHierarchy) { detail = go.name + " is inactive."; return false; }
                var component = ResolvePropertyComponent(s, go, out string error);
                if(component == null) { detail = error; return false; }
                if(string.IsNullOrWhiteSpace(s.property)) { detail = "Property is required for propertyChange checks."; return false; }
                using var serialized = new SerializedObject(component);
                var property = serialized.FindProperty(s.property.Trim());
                if(property == null) { detail = "Missing serialized property " + s.property.Trim() + " on " + s.component.Trim() + "."; return false; }
                string prefix;
                string value;
                switch(property.propertyType)
                {
                    case SerializedPropertyType.Boolean:
                        prefix = "bool"; value = property.boolValue ? "true" : "false"; break;
                    case SerializedPropertyType.Integer:
                        prefix = "int"; value = property.longValue.ToString(CultureInfo.InvariantCulture); break;
                    case SerializedPropertyType.Float:
                        prefix = "float"; value = property.doubleValue.ToString("R", CultureInfo.InvariantCulture); break;
                    case SerializedPropertyType.String:
                        prefix = "string"; value = property.stringValue ?? ""; break;
                    case SerializedPropertyType.Vector2:
                        prefix = "vector2"; value = property.vector2Value.x.ToString("R", CultureInfo.InvariantCulture) + "," +
                            property.vector2Value.y.ToString("R", CultureInfo.InvariantCulture); break;
                    case SerializedPropertyType.Vector3:
                        prefix = "vector3"; value = property.vector3Value.x.ToString("R", CultureInfo.InvariantCulture) + "," +
                            property.vector3Value.y.ToString("R", CultureInfo.InvariantCulture) + "," +
                            property.vector3Value.z.ToString("R", CultureInfo.InvariantCulture); break;
                    case SerializedPropertyType.Enum:
                        prefix = "enum";
                        value = property.enumValueIndex >= 0 && property.enumValueIndex < property.enumNames.Length
                            ? property.enumNames[property.enumValueIndex]
                            : property.intValue.ToString(CultureInfo.InvariantCulture);
                        break;
                    default:
                        detail = "Unsupported serialized property type " + property.propertyType + " for " + s.property.Trim() + ".";
                        return false;
                }
                canonical = prefix + ":" + value;
                detail = s.target + "." + s.component.Trim() + "." + s.property.Trim() + "=" + canonical;
                return true;
            }
            catch(Exception e) { detail = e.Message; return false; }
        }
        private static Component ResolvePropertyComponent(Step s, GameObject go, out string error)
        {
            error = null;
            if(string.IsNullOrWhiteSpace(s.component))
            {
                error = "Component is required for propertyChange checks.";
                return null;
            }
            string name = s.component.Trim();
            var matches = go.GetComponents<Component>()
                .Where(c => c && (c.GetType().Name == name || c.GetType().FullName == name)).ToArray();
            if(matches.Length == 0) { error = "Missing component " + name + " on " + s.target + "."; return null; }
            if(matches.Length > 1) { error = "More than one " + name + " component on " + s.target + "."; return null; }
            return matches[0];
        }
        private static bool TryPropertyNumber(string canonical, out double value)
        {
            value = 0;
            if(string.IsNullOrEmpty(canonical)) return false;
            int separator = canonical.IndexOf(':');
            if(separator <= 0) return false;
            string prefix = canonical.Substring(0, separator);
            if(prefix != "int" && prefix != "float") return false;
            return double.TryParse(canonical.Substring(separator + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value);
        }
        private static Check PropertyChange(string label, Step s, Context context, string baselineMode)
        {
            var go = Resolve(s.target);
            if(!go.activeInHierarchy) return Result(label, false, go.name + " is inactive.", s.target, s.expected, "inactive", s.tolerance);
            if(ResolvePropertyComponent(s, go, out string componentError) == null)
                return Result(label, false, componentError, s.target, s.expected, "missing component", s.tolerance);
            string baseline = baselineMode == "sequence"
                ? context?.SequencePropertyBaseline?.Invoke(s)
                : context?.PropertyBaseline?.Invoke(s);
            if(string.IsNullOrWhiteSpace(baseline))
                return Result(label, false, "Property change requires a " + baselineMode + " baseline captured before the phase or sequence.",
                    s.target, s.expected, "missing baseline", s.tolerance, "", "Capture the serialized property before input starts using GameplayTakes or pass a baseline delegate.");
            if(!TryCaptureProperty(s, out string current, out string captureDetail))
                return Result(label, false, captureDetail, s.target, s.expected, "unavailable", s.tolerance, "",
                    "Resolve the configured component and serialized property before running gameplay input.");
            string expected = (s.expected ?? "").Trim();
            double before = 0, after = 0;
            bool numeric = TryPropertyNumber(baseline, out before);
            if(numeric) numeric = TryPropertyNumber(current, out after);
            bool changed = !string.Equals(baseline, current, StringComparison.Ordinal);
            if(TryPropertyToken(expected, out bool wantsChanged))
            {
                bool ok = wantsChanged ? changed : !changed;
                string actual = changed ? "changed" : "unchanged";
                string expectedText = wantsChanged ? "changed" : "unchanged";
                string detail = captureDetail + " changed from " + baseline + " to " + current +
                    (numeric ? "; delta " + (after - before).ToString("0.####", CultureInfo.InvariantCulture) : "");
                string cause = ok ? null :
                    "The serialized property " + s.property.Trim() + " " + (wantsChanged ? "did not change" : "changed unexpectedly") +
                    " during the " + baselineMode + ".";
                return Result(label, ok, detail, s.target, expectedText, actual, s.tolerance, "", cause);
            }
            if(!numeric)
                return Result(label, false, "Property change expected a numeric delta, but baseline=" + baseline +
                    " and current=" + current + " are not numeric.", s.target, expected, current, s.tolerance, "",
                    "Use changed/unchanged for non-numeric serialized properties or a numeric property for delta assertions.");
            string op;
            float expectedDelta;
            try
            {
                op = NormalizeComparison(string.IsNullOrWhiteSpace(s.comparison) ? "eq" : s.comparison);
                expectedDelta = ParseNumber(expected, "Invalid propertyChange expected value");
            }
            catch(ArgumentException e) { return Result(label, false, e.Message, s.target, expected, current); }
            double delta = after - before;
            double slack = Math.Max(0f, s.tolerance);
            bool passed;
            switch(op)
            {
                case "gt": passed = delta > expectedDelta + slack; break;
                case "ge": passed = delta >= expectedDelta - slack; break;
                case "lt": passed = delta < expectedDelta - slack; break;
                case "le": passed = delta <= expectedDelta + slack; break;
                case "eq": passed = Math.Abs(delta - expectedDelta) <= Math.Max(slack, .0001d); break;
                case "ne": passed = Math.Abs(delta - expectedDelta) > Math.Max(slack, .0001d); break;
                case "between":
                    double low = Math.Min(expectedDelta, s.distance), high = Math.Max(expectedDelta, s.distance);
                    passed = delta >= low - slack && delta <= high + slack; break;
                default: passed = false; break;
            }
            string actualDelta = delta.ToString("0.####", CultureInfo.InvariantCulture);
            string expectedTextNumeric = op + " " + expectedDelta.ToString("0.####", CultureInfo.InvariantCulture) +
                (op == "between" ? ".." + s.distance.ToString("0.####", CultureInfo.InvariantCulture) : "");
            string detailNumeric = captureDetail + " changed from " + baseline + " to " + current + " (delta " + actualDelta + ")";
            string likely = passed ? null :
                "The serialized property " + s.property.Trim() + " delta " + actualDelta + " did not satisfy " + expectedTextNumeric +
                " during the " + baselineMode + ".";
            return Result(label, passed, detailNumeric, s.target, expectedTextNumeric, "delta " + actualDelta, s.tolerance, "", likely);
        }
        private static Check Generic(string label, Step s, string kind)
        {
            if((kind == "component" || kind == "componentAbsent" || kind == "componentEnabled" ||
                kind == "enabled" || kind == "trigger" || kind == "script" || kind == "property") &&
               string.IsNullOrWhiteSpace(s.component))
                return Result(label, false, "Component is required for " + kind + ".", s.target, s.expected);
            if(kind == "property" && string.IsNullOrWhiteSpace(s.property))
                return Result(label, false, "Property is required for property checks.", s.target, s.expected);
            if(kind == "property" && s.expected == null)
                return Result(label, false, "Expected value is required for property checks.", s.target);
            bool expected = false;
            if(BoolKinds.Contains(kind, StringComparer.Ordinal) &&
               !bool.TryParse(s.expected, out expected))
                return Result(label, false, "Expected true or false.", s.target, s.expected);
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
            string expectedText = s.expected;
            if(string.IsNullOrWhiteSpace(expectedText) && s.vector != Vector3.zero) expectedText = VectorText(s.vector);
            if(kind == "position" || kind == "scale") expectedText = VectorText(s.vector);
            if(result.passed)
            {
                string subject = string.IsNullOrWhiteSpace(s.target) ? s.kind : s.kind + " " + s.target;
                if(!string.IsNullOrWhiteSpace(s.property)) subject += " " + s.property;
                return Result(label, true, subject + " verified", s.target, expectedText, "matched", s.tolerance,
                    kind == "position" || kind == "scale" ? "m" : "");
            }
            string cause = "The project runtime evaluator reported that the " + kind + " condition is not satisfied for " + s.target + ".";
            return Result(label, false, result.detail, s.target, expectedText, result.detail, s.tolerance, "", cause);
        }

        private static Check Result(string label, bool passed, string detail,
            string target = null, string expected = null, string actual = null,
            float? tolerance = null, string unit = null, string likelyCause = null)
        {
            bool inferred = !passed && !string.IsNullOrWhiteSpace(likelyCause);
            return new Check {
                label = label, passed = passed,
                detail = passed ? "Verified - " + detail : detail,
                target = target ?? "",
                expected = expected ?? "",
                actual = actual ?? "",
                tolerance = tolerance ?? 0f,
                unit = unit ?? "",
                explanation = inferred ? likelyCause : detail,
                explanationBasis = inferred ? "inferred" : "measured",
                likelyCause = likelyCause ?? ""
            };
        }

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
            new Check {
                label = c.label, passed = c.passed, detail = c.detail,
                target = c.target, expected = c.expected, actual = c.actual,
                tolerance = c.tolerance, unit = c.unit,
                explanation = c.explanation, explanationBasis = c.explanationBasis,
                likelyCause = c.likelyCause, kind = c.kind, component = c.component, property = c.property
            };
        public static void Validate(Step[] steps) => RuntimeChecks.Validate(steps);
        public static Check Evaluate(Step s) => Convert(RuntimeChecks.Evaluate(s));
        public static Check[] Evaluate(Step[] steps) =>
            RuntimeChecks.Evaluate(steps).Select(Convert).ToArray();
    }
}
