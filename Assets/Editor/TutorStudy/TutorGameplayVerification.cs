using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    // X07 portable gameplay verification primitives. Generates deterministic,
    // bounded plans consumable by the existing approved VirtualInput pipeline.
    // Planning and classification are read-only and never mutate learner data.
    public static class TutorGameplayVerification
    {
        public const string CatalogSchema = "tutor-verification-catalog-1";
        public const string PlanSchema = "tutor-verification-plan-1";
        public const string OutcomeSchema = "tutor-verification-outcome-1";
        public const int MaxCases = 16, MaxSeed = 999999, MaxRetries = 2, MaxHistory = 16, MaxItems = 160;
        public const int MaxEvidenceChecks = 32, MaxEvidenceMeasurements = 16, MaxAssertionLabels = 64;

        [Serializable] public class PatternInfo
        {
            public string id, title, category, description;
            public string[] primitives, tags, prerequisites;
            public int phaseCount, measurementCount, assertionCount, boundedRetries;
            public float estimatedDuration;
        }
        [Serializable] public class Catalog
        {
            public string schema = CatalogSchema, version, generatedUtc;
            public bool readOnly = true, deterministic = true, bounded = true;
            public string[] suites, inputPrimitives, measurementKinds, limitations;
            public PatternInfo[] patterns;
            public string[] items;
        }
        [Serializable] public class PrerequisiteCheck
        {
            public string id, detail;
            public bool satisfied, environmentOnly;
        }
        [Serializable] public class PlanCase
        {
            public string id, pattern, label, target, category, baselineId, failurePolicy;
            public int seed, boundedRetries;
            public bool expectedFailure, deterministic = true, cleanupRequired = true, readOnlyPlan = true;
            public float estimatedDurationSeconds, timeoutSeconds;
            public InputPhase[] phases;
            public RuntimeMeasurements.Config[] measurements;
            public RuntimeChecks.Step[] assertions;
            public PrerequisiteCheck[] prerequisites;
            public string[] tags, primitiveCoverage, items, limitations;
            public string parametersJson;
        }
        [Serializable] public class Plan
        {
            public string schema = PlanSchema, version, generatedUtc, suite, source;
            public int seed, requestedCases, boundedRetries;
            public bool readOnly = true, deterministic = true, bounded = true, executable = true, progressMutation = false;
            public float estimatedDurationSeconds;
            public string[] warnings, limitations, items;
            public PlanCase[] cases;
        }
        [Serializable] public class OutcomeCheck
        {
            public string label, kind, target, detail;
            public bool passed;
        }
        [Serializable] public class OutcomeMeasurement
        {
            public string kind, target, reason;
            public bool valid;
            public int sampleCount;
        }
        [Serializable] public class Outcome
        {
            public string schema = OutcomeSchema, caseId, pattern, status, cleanupOverall, summary, evaluatedUtc;
            public string baselineId, failurePolicy;
            public int checksPassed, checksFailed, measurementsValid, measurementsInvalid;
            public bool passed, unexpectedFailure, expectedFailure, retryable, progressMutation = false;
            public string[] items, limitations, assertionLabels, missingAssertions;
            public OutcomeCheck[] checkEvidence;
            public OutcomeMeasurement[] measurementEvidence;
        }
        [Serializable] public class Comparison
        {
            public string schema = OutcomeSchema, caseId, pattern, summary;
            public string baselineId, currentBaselineId;
            public bool compatible, baselineCompatible, regression, improved, statusChanged;
            public int checkDelta, measurementDelta;
            public string baselineStatus, currentStatus;
            public string[] checkRegressions, checkImprovements, measurementRegressions, measurementImprovements;
            public string[] missingAssertions, details;
        }
        private static readonly List<Outcome> History = new List<Outcome>();
        private static readonly string[] CoreInputs = {
            "keyboard-hold", "keyboard-combo", "keyboard-release", "mouse-delta", "mouse-button-hold",
            "mouse-scroll", "gamepad-button-hold", "gamepad-stick", "gamepad-trigger", "touch-contact",
            "touch-move", "touch-release", "sustained-phase", "impulse-phase", "recovery-phase"
        };
        private static readonly string[] MeasurementKinds = {
            "displacement", "speed", "velocity", "peakHeight", "jumpHeight", "grounding",
            "groundedTransitions", "landingTime", "rotation"
        };
        private static readonly string[] PatternIds = {
            "walk-forward", "run-sprint", "strafe-right", "movement-stop", "jump-arc",
            "coyote-buffer", "camera-orbit", "camera-relative", "mouse-drag-scroll",
            "gamepad-move", "gamepad-jump", "touch-drag-look"
        };

        public static Catalog GetCatalog()
        {
            var list = BuildCases("all", "Player", 0, 0, false, "default");
            var patterns = list.GroupBy(c => c.pattern).Select(g => g.First()).Select(c => new PatternInfo {
                id = c.pattern, title = Title(c.pattern), category = c.category, description = DescribePattern(c.pattern),
                primitives = c.primitiveCoverage, tags = c.tags, prerequisites = c.prerequisites.Select(p => p.id).ToArray(),
                phaseCount = c.phases.Length, measurementCount = c.measurements.Length,
                assertionCount = c.assertions.Length, boundedRetries = c.boundedRetries,
                estimatedDuration = c.estimatedDurationSeconds
            }).ToArray();
            var catalog = new Catalog {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                suites = new[] {"locomotion", "jump", "camera", "input", "all"},
                patterns = patterns,
                inputPrimitives = CoreInputs,
                measurementKinds = MeasurementKinds,
                limitations = new[]
                {
                    "Plans target the optional Input System virtual transport for keyboard/mouse, gamepad and touch when phases request them. Execution requires one active PlayerInput control scheme covering the requested virtual devices; a mixed device combination needs a combined scheme or separate sequences.",
                    "Camera-relative plans resolve the active MainCamera-tagged camera unless a runtime assertion specifies an explicit reference transform.",
                    "Assertions evaluate generic transforms, grounding, input/application focus and measurements; project-specific gameplay outcomes still need project validators or runtime assertions.",
                    "A plan is not execution evidence. Submit its phases and measurements through the approved input.sequence/input.start bridge or tutor_input MCP path and inspect returned checks, measurements, cleanup and evidence. Physical observations require a separate approved focused input.observe session."
                }
            };
            catalog.items = CatalogItems(catalog);
            return catalog;
        }

        public static Plan CreatePlan(string suite = "locomotion", string pattern = "", string target = "Player",
            int seed = 0, int retries = 0, bool expectedFailure = false, string baseline = "none")
        {
            string suiteId = string.IsNullOrWhiteSpace(suite) ? "locomotion" : suite.Trim().ToLowerInvariant();
            string pat = (pattern ?? "").Trim().ToLowerInvariant();
            string tgt = string.IsNullOrWhiteSpace(target) ? "Player" : target.Trim();
            if(tgt.Length > 120) throw new ArgumentException("Verification target must be <= 120 characters.");
            if(seed < 0 || seed > MaxSeed) throw new ArgumentException("Seed must be between 0 and " + MaxSeed + ".");
            retries = Mathf.Clamp(retries, 0, MaxRetries);
            bool all = suiteId == "all";
            if(!all && suiteId != "locomotion" && suiteId != "jump" && suiteId != "camera" && suiteId != "input")
                throw new ArgumentException("Unknown verification suite: " + suiteId);
            if(pat.Length > 0 && !PatternIds.Contains(pat))
                throw new ArgumentException("Unknown verification pattern: " + pat);
            var cases = BuildCases(suiteId, tgt, seed, retries, expectedFailure, baseline);
            if(pat.Length > 0)
            {
                cases = cases.Where(c => c.pattern == pat).ToArray();
                if(cases.Length == 0) throw new ArgumentException("Pattern " + pat + " is not part of suite " + suiteId + ".");
            }
            if(cases.Length > MaxCases) cases = cases.Take(MaxCases).ToArray();
            var plan = new Plan {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                suite = suiteId, source = "TutorGameplayVerification", seed = seed, requestedCases = cases.Length,
                boundedRetries = retries, cases = cases,
                estimatedDurationSeconds = cases.Sum(c => c.estimatedDurationSeconds),
                warnings = cases.Where(c => c.prerequisites.Any(p => !p.satisfied && !p.environmentOnly))
                    .Select(c => c.id + ": " + string.Join(", ", c.prerequisites.Where(p => !p.satisfied && !p.environmentOnly).Select(p => p.id)))
                    .ToArray(),
                limitations = new[]
                {
                    "Read-only plan: no input is started and no progress or scene object is modified.",
                    "Execute only via approved input.sequence/input.start in Play Mode; a plan is not a test pass.",
                    "Plans are deterministic for identical suite, pattern, target, seed, retries and baseline."
                }
            };
            ValidatePlan(plan);
            var lines = new List<string> {
                "verification.schema=" + PlanSchema, "verification.suite=" + plan.suite,
                "verification.seed=" + plan.seed, "verification.caseCount=" + plan.cases.Length,
                "verification.deterministic=true;readOnly=true;progressMutation=false",
                "verification.estimatedDurationSeconds=" + plan.estimatedDurationSeconds.ToString("F2", CultureInfo.InvariantCulture)
            };
            foreach(var c in plan.cases)
                lines.Add("verification.case[" + c.pattern + "]=id=" + c.id + ";phases=" + c.phases.Length +
                    ";measurements=" + c.measurements.Length + ";assertions=" + c.assertions.Length + ";expectedFailure=" +
                    (c.expectedFailure ? "true" : "false") + ";policy=" + c.failurePolicy);
            foreach(var w in plan.warnings.Take(8)) lines.Add("verification.warning=" + w);
            plan.items = lines.Take(MaxItems).ToArray();
            return plan;
        }

        private static PlanCase[] BuildCases(string suite, string target, int seed, int retries, bool expectedFailure, string baseline)
        {
            var ids = suite == "all" ? PatternIds :
                suite == "locomotion" ? new[] {"walk-forward", "run-sprint", "strafe-right", "movement-stop"} :
                suite == "jump" ? new[] {"jump-arc", "coyote-buffer"} :
                suite == "camera" ? new[] {"camera-orbit", "camera-relative"} :
                suite == "input" ? new[] {"mouse-drag-scroll", "camera-orbit", "gamepad-move", "gamepad-jump", "touch-drag-look"} : new[] {"walk-forward"};
            return ids.Select(id => BuildCase(id, target, seed, retries, expectedFailure, baseline)).ToArray();
        }

        private static PlanCase BuildCase(string pattern, string target, int seed, int retries, bool expectedFailure, string baseline)
        {
            float scale = 1f + ((seed % 7) - 3) * .02f;
            var phases = new List<InputPhase>();
            var configs = new List<RuntimeMeasurements.Config>();
            var assertions = new List<RuntimeChecks.Step>();
            var coverage = new List<string>();
            string category = "movement";
            float estimated;
            void AddConfig(string kind, int phase = 0)
            {
                configs.Add(new RuntimeMeasurements.Config {kind = kind, target = target, phase = phase});
            }
            void AddAssertion(RuntimeChecks.Step step)
            {
                step.target = string.IsNullOrWhiteSpace(step.target) ? target : step.target;
                assertions.Add(step);
            }
            switch(pattern)
            {
                case "walk-forward":
                    phases.Add(Phase(new[] {"W"}, 1.0f, "walk forward"));
                    AddAssertion(Move("Walk moves forward", target, .18f * scale, 5f, Vector3.forward, .05f, 15f));
                    coverage.AddRange(new[] {"keyboard-hold", "sustained-phase"});
                    AddConfig("displacement"); AddConfig("speed"); AddConfig("velocity");
                    break;
                case "run-sprint":
                    phases.Add(Phase(new[] {"W", "LeftShift"}, 1.0f, "sprint forward"));
                    AddAssertion(Move("Sprint moves forward", target, .3f * scale, 8f, Vector3.forward, .07f, 15f));
                    coverage.AddRange(new[] {"keyboard-combo", "keyboard-release", "sustained-phase"});
                    AddConfig("displacement"); AddConfig("speed"); AddConfig("velocity");
                    break;
                case "strafe-right":
                    phases.Add(Phase(new[] {"D"}, .8f, "strafe right"));
                    AddAssertion(Move("Strafe moves right", target, .12f * scale, 5f, Vector3.right, .05f, 15f));
                    coverage.AddRange(new[] {"keyboard-hold", "sustained-phase"});
                    AddConfig("displacement"); AddConfig("speed"); AddConfig("velocity");
                    break;
                case "movement-stop":
                    phases.Add(Phase(new[] {"W"}, .7f, "move forward"));
                    phases.Add(Phase(Array.Empty<string>(), .5f, "release and settle"));
                    AddAssertion(new RuntimeChecks.Step {label = "Forward movement occurred", kind = "movement", target = target,
                        distance = .12f * scale, maxDistance = 5f, tolerance = .05f, direction = Vector3.forward, directionTolerance = 15f});
                    AddAssertion(new RuntimeChecks.Step {label = "Stopped after release", kind = "movement", target = target,
                        expected = "still", tolerance = .08f, baseline = "phase"});
                    coverage.AddRange(new[] {"keyboard-hold", "keyboard-release", "recovery-phase"});
                    AddConfig("displacement"); AddConfig("speed"); AddConfig("velocity");
                    break;
                case "jump-arc":
                    category = "jump";
                    phases.Add(Phase(new[] {"Space"}, .65f, "jump and observe airborne"));
                    phases.Add(Phase(Array.Empty<string>(), .9f, "release and land"));
                    AddAssertion(new RuntimeChecks.Step {label = "Airborne while Space held", kind = "grounded", target = target,
                        expected = "false", tolerance = .05f});
                    AddAssertion(new RuntimeChecks.Step {label = "Grounded after landing", kind = "grounded", target = target,
                        expected = "true", tolerance = .05f});
                    coverage.AddRange(new[] {"impulse-phase", "keyboard-release", "recovery-phase"});
                    AddConfig("peakHeight"); AddConfig("jumpHeight"); AddConfig("landingTime"); AddConfig("grounding");
                    break;
                case "coyote-buffer":
                    category = "jump";
                    phases.Add(Phase(new[] {"W"}, .35f, "approach ledge"));
                    phases.Add(Phase(new[] {"Space"}, .18f, "buffered jump press"));
                    phases.Add(Phase(Array.Empty<string>(), .6f, "airtime"));
                    phases.Add(Phase(new[] {"Space"}, .18f, "second jump input"));
                    var approachMove = Move("Approach moved forward", target, .05f, 4f, Vector3.forward, .06f, 25f);
                    AddAssertion(approachMove);
                    AddAssertion(new RuntimeChecks.Step {label = "Approach remains grounded", kind = "grounded", target = target,
                        expected = "true", tolerance = .05f});
                    AddAssertion(new RuntimeChecks.Step {label = "Buffered jump leaves ground", kind = "grounded", target = target,
                        expected = "false", tolerance = .05f});
                    AddAssertion(new RuntimeChecks.Step {label = "Buffered jump grounding transition observed", kind = "measurement",
                        target = target, measurement = "grounding", metric = "transitions", comparison = "ge", expected = "1"});
                    AddConfig("peakHeight"); AddConfig("landingTime"); AddConfig("grounding"); AddConfig("groundedTransitions");
                    coverage.AddRange(new[] {"keyboard-combo", "impulse-phase", "keyboard-release", "recovery-phase"});
                    break;
                case "camera-orbit":
                    category = "camera";
                    phases.Add(Phase(Array.Empty<string>(), .7f, "look with mouse delta", 120f, -25f, 0f));
                    phases.Add(Phase(new[] {"Q"}, .45f, "yaw input"));
                    AddAssertion(new RuntimeChecks.Step {label = "Mouse look rotates target or rig", kind = "rotation", target = target,
                        mode = "delta", expected = "changed", tolerance = .5f, baseline = "sequence"});
                    AddConfig("rotation");
                    coverage.AddRange(new[] {"mouse-delta", "keyboard-hold", "sustained-phase"});
                    break;
                case "camera-relative":
                    category = "camera";
                    phases.Add(Phase(new[] {"W", "D"}, .85f, "diagonal camera-relative movement"));
                    AddAssertion(new RuntimeChecks.Step {label = "Camera forward-right movement occurred", kind = "cameraMovement", target = target,
                        mode = "forwardRight", distance = .12f * scale, maxDistance = 6f, tolerance = .06f, directionTolerance = 35f});
                    AddConfig("displacement"); AddConfig("velocity"); AddConfig("rotation");
                    coverage.AddRange(new[] {"keyboard-combo", "sustained-phase"});
                    break;
                case "mouse-drag-scroll":
                    category = "input";
                    phases.Add(Phase(Array.Empty<string>(), .5f, "left drag delta", 85f, 35f, 0f, new[] {"left"}));
                    phases.Add(Phase(Array.Empty<string>(), .4f, "right drag and wheel", -40f, 10f, 1.5f, new[] {"right"}));
                    AddAssertion(new RuntimeChecks.Step {label = "Pointer input changes rotation", kind = "rotation", target = target,
                        mode = "delta", expected = "changed", tolerance = .5f, baseline = "sequence"});
                    AddConfig("rotation"); AddConfig("displacement");
                    coverage.AddRange(new[] {"mouse-delta", "mouse-button-hold", "mouse-scroll", "sustained-phase"});
                    break;
                case "gamepad-move":
                    category = "input";
                    phases.Add(new InputPhase {gamepadButtons = Array.Empty<string>(), leftStickY = 1f, duration = .85f,
                        label = "gamepad forward stick"});
                    AddAssertion(Move("Gamepad left stick moves forward", target, .12f * scale, 6f, Vector3.forward, .06f, 18f));
                    AddConfig("displacement"); AddConfig("speed"); AddConfig("velocity");
                    coverage.AddRange(new[] {"gamepad-stick", "sustained-phase"});
                    break;
                case "gamepad-jump":
                    category = "input";
                    phases.Add(new InputPhase {gamepadButtons = new[] {"south"}, leftTrigger = .5f, duration = .65f,
                        label = "gamepad jump button"});
                    phases.Add(new InputPhase {duration = .9f, label = "release and land"});
                    AddAssertion(new RuntimeChecks.Step {label = "Airborne while gamepad South held", kind = "grounded",
                        target = target, expected = "false", tolerance = .05f});
                    AddAssertion(new RuntimeChecks.Step {label = "Grounded after gamepad landing", kind = "grounded",
                        target = target, expected = "true", tolerance = .05f});
                    AddConfig("peakHeight"); AddConfig("jumpHeight"); AddConfig("landingTime"); AddConfig("grounding");
                    coverage.AddRange(new[] {"gamepad-button-hold", "gamepad-trigger", "impulse-phase", "recovery-phase"});
                    break;
                case "touch-drag-look":
                    category = "input";
                    phases.Add(new InputPhase {touches = new[] {new TouchPoint {id = 1, x = .35f, y = .5f}},
                        duration = .4f, label = "touch began on look area"});
                    phases.Add(new InputPhase {touches = new[] {new TouchPoint {id = 1, x = .65f, y = .5f}},
                        duration = .4f, label = "touch drag"});
                    phases.Add(new InputPhase {touches = Array.Empty<TouchPoint>(), duration = .25f, label = "touch release"});
                    AddAssertion(new RuntimeChecks.Step {label = "Touch drag changes rotation", kind = "rotation", target = target,
                        mode = "delta", expected = "changed", tolerance = .5f, baseline = "sequence"});
                    AddConfig("rotation");
                    coverage.AddRange(new[] {"touch-contact", "touch-move", "touch-release"});
                    break;
                default: throw new ArgumentException("Unknown verification pattern: " + pattern);
            }
            estimated = phases.Sum(p => p.duration);
            // Attach assertions to phases for the existing GameplayTakes sequence evaluator.
            if(pattern == "jump-arc")
            {
                phases[0].assertions = new[] {assertions[0]};
                phases[1].assertions = new[] {assertions[1]};
            }
            else if(pattern == "movement-stop")
            {
                phases[0].assertions = new[] {assertions[0]};
                phases[1].assertions = new[] {assertions[1]};
            }
            else if(pattern == "coyote-buffer")
            {
                phases[0].assertions = assertions.Where(a => a.label == "Approach moved forward" || a.label == "Approach remains grounded").ToArray();
                phases[1].assertions = assertions.Where(a => a.label == "Buffered jump leaves ground").ToArray();
                phases[2].assertions = assertions.Where(a => a.label == "Buffered jump grounding transition observed").ToArray();
            }
            else if(pattern == "gamepad-jump")
            {
                phases[0].assertions = new[] {assertions[0]};
                phases[1].assertions = new[] {assertions[1]};
            }
            else if(assertions.Count > 0) phases[phases.Count - 1].assertions = assertions.ToArray();
            var caseId = Hash(pattern + "|" + target + "|" + seed + "|" + retries + "|" + expectedFailure + "|" + baseline).Substring(0, 16);
            var result = new PlanCase {
                id = caseId, pattern = pattern, label = Title(pattern), target = target, category = category,
                seed = seed, boundedRetries = retries, expectedFailure = expectedFailure, baselineId = baseline,
                failurePolicy = expectedFailure ? "expected-failure" : "strict",
                phases = phases.ToArray(), measurements = configs.ToArray(), assertions = assertions.ToArray(),
                prerequisites = Prerequisites(target, pattern),
                tags = new[] {category, expectedFailure ? "expected-failure" : "strict", "generic"},
                primitiveCoverage = coverage.Distinct().ToArray(),
                parametersJson = "{\"seed\":" + seed + ",\"scale\":" + scale.ToString("F3", CultureInfo.InvariantCulture) +
                    ",\"target\":\"" + target.Replace("\"", "") + "\"}",
                estimatedDurationSeconds = estimated, timeoutSeconds = Mathf.Clamp(estimated * 4f + 5f, 8f, 60f)
            };
            result.items = new[] {
                "case=" + result.id, "pattern=" + pattern, "category=" + category, "target=" + target,
                "phases=" + result.phases.Length, "measurements=" + result.measurements.Length,
                "assertions=" + result.assertions.Length, "expectedFailure=" + (expectedFailure ? "true" : "false"),
                "boundedRetries=" + retries, "estimatedDurationSeconds=" + estimated.ToString("F2", CultureInfo.InvariantCulture)
            };
            result.limitations = new[]
            {
                "Calibrate generic assertions for actor speed, jump force, camera rig and colliders.",
                "Camera-relative movement compares against the active MainCamera-tagged camera unless an explicit reference transform is supplied.",
                "Play Mode and a matching PlayerInput scheme are required; capture returned evidence."
            };
            return result;
        }

        private static InputPhase Phase(string[] keys, float duration, string label, float dx = 0f, float dy = 0f, float scroll = 0f, string[] buttons = null) =>
            new InputPhase {keys = keys, duration = duration, label = label, dx = dx, dy = dy, scroll = scroll, buttons = buttons};

        private static RuntimeChecks.Step Move(string label, string target, float distance, float maxDistance, Vector3 direction, float tolerance, float directionTolerance) =>
            new RuntimeChecks.Step {label = label, kind = "movement", target = target, distance = distance, maxDistance = maxDistance,
                tolerance = tolerance, direction = direction, directionTolerance = directionTolerance};

        private static PrerequisiteCheck[] Prerequisites(string target, string pattern)
        {
            var list = new List<PrerequisiteCheck>();
            bool input = VirtualInput.Available;
            list.Add(new PrerequisiteCheck {id = "input-system", satisfied = input, environmentOnly = false,
                detail = input ? "VirtualInput/GameplayTakes registered." : "Optional Input System support is unavailable."});
            bool playing = EditorApplication.isPlaying;
            list.Add(new PrerequisiteCheck {id = "playmode", satisfied = playing, environmentOnly = true,
                detail = playing ? "Play Mode is active." : "Plan is valid; execution requires Play Mode."});
            GameObject found = null;
            string targetDetail = "";
            try { found = RuntimeChecks.Resolve(target); targetDetail = "Resolved " + found.name + "."; }
            catch(Exception e) { targetDetail = e.Message; }
            list.Add(new PrerequisiteCheck {id = "target", satisfied = found != null, environmentOnly = false, detail = targetDetail});
            bool actor = found != null && (found.GetComponent<CharacterController>() != null || found.GetComponent<Rigidbody>() != null || found.GetComponent<Rigidbody2D>() != null);
            if(pattern == "walk-forward" || pattern == "run-sprint" || pattern == "strafe-right" || pattern == "movement-stop" ||
               pattern == "coyote-buffer" || pattern == "camera-relative" || pattern == "jump-arc" || pattern == "gamepad-move" || pattern == "gamepad-jump")
                list.Add(new PrerequisiteCheck {id = "actor-motion", satisfied = actor, environmentOnly = false,
                    detail = actor ? "CharacterController/Rigidbody component found." : "Target has no CharacterController or Rigidbody."});
            if(pattern == "jump-arc" || pattern == "coyote-buffer" || pattern == "gamepad-jump")
            {
                bool controller = found != null && found.GetComponent<CharacterController>() != null;
                list.Add(new PrerequisiteCheck {id = "grounding", satisfied = controller, environmentOnly = false,
                    detail = controller ? "CharacterController found for grounded observations." :
                        found == null ? "Target missing." : "Grounded checks require a CharacterController on the target."});
            }
            if(pattern == "camera-relative")
            {
                bool mainCamera = Camera.main != null;
                list.Add(new PrerequisiteCheck {id = "camera-reference", satisfied = mainCamera, environmentOnly = false,
                    detail = mainCamera ? "Active MainCamera-tagged camera found." : "Camera-relative movement requires an active camera tagged MainCamera."});
            }
            Type playerInputType = Type.GetType("UnityEngine.InputSystem.PlayerInput, Unity.InputSystem");
            Behaviour playerInput = found != null && playerInputType != null ? found.GetComponent(playerInputType) as Behaviour : null;
            bool hasPlayerInput = playerInput != null && playerInput.enabled;
            list.Add(new PrerequisiteCheck {id = "player-input", satisfied = hasPlayerInput, environmentOnly = false,
                detail = hasPlayerInput ? "PlayerInput component found on the target." :
                    found == null ? "Target missing." : "Approved virtual-input execution requires an enabled PlayerInput on the target."});
            if(pattern == "gamepad-move" || pattern == "gamepad-jump")
                list.Add(new PrerequisiteCheck {id = "gamepad-transport", satisfied = VirtualInput.GamepadSupported, environmentOnly = false,
                    detail = VirtualInput.GamepadSupported ? "Optional Input System gamepad transport is available." : "Optional Input System gamepad support is unavailable."});
            if(pattern == "touch-drag-look")
                list.Add(new PrerequisiteCheck {id = "touch-transport", satisfied = VirtualInput.TouchSupported, environmentOnly = false,
                    detail = VirtualInput.TouchSupported ? "Optional Input System touch transport is available." : "Optional Input System touch support is unavailable."});
            if(pattern == "jump-arc" || pattern == "coyote-buffer" || pattern == "movement-stop" || pattern == "camera-orbit" ||
               pattern == "mouse-drag-scroll" || pattern == "camera-relative" || pattern == "gamepad-move" ||
               pattern == "gamepad-jump" || pattern == "touch-drag-look")
                list.Add(new PrerequisiteCheck {id = "cleanup-contract", satisfied = true, environmentOnly = true,
                    detail = "The approved sequence runner restores devices, settings, background behavior and checks independentRestoration."});
            return list.ToArray();
        }

        public static void ValidatePlan(Plan plan)
        {
            if(plan == null || plan.cases == null || plan.cases.Length == 0 || plan.cases.Length > MaxCases)
                throw new ArgumentException("Verification plan must contain 1-" + MaxCases + " cases.");
            foreach(var c in plan.cases)
            {
                if(c == null || string.IsNullOrWhiteSpace(c.pattern)) throw new ArgumentException("Invalid verification case.");
                if(c.expectedFailure) { if(c.failurePolicy != "expected-failure") throw new ArgumentException("Expected failure policy mismatch."); }
                VirtualInput.Validate(c.phases, c.measurements);
                RuntimeMeasurements.Validate(c.measurements);
                if(c.phases.Sum(p => p.duration) > 20f) throw new ArgumentException("Case duration exceeds 20 seconds: " + c.pattern);
                foreach(var p in c.phases)
                    if(p.assertions != null && p.assertions.Length > 0) RuntimeChecks.Validate(p.assertions);
                if(c.assertions != null && c.assertions.Length > 0) RuntimeChecks.Validate(c.assertions);
                if(c.measurements.Length > RuntimeMeasurements.MaxConfigs) throw new ArgumentException("Too many measurements.");
            }
        }

        public static Outcome Classify(PlanCase planCase, LocalBridge.Response response, string cleanupOverall = null)
        {
            if(planCase == null) throw new ArgumentNullException(nameof(planCase));
            var checks = response?.checks ?? Array.Empty<RuntimeChecks.Check>();
            var measurements = response?.measurements ?? Array.Empty<RuntimeMeasurements.Result>();
            int passed = checks.Count(c => c != null && c.passed), failed = checks.Length - passed;
            int valid = 0, invalid = 0;
            foreach(var m in measurements)
                if(m != null && m.valid) valid++; else invalid++;
            string cleanup = cleanupOverall ?? response?.cleanup?.overall ?? "unknown";
            string status = "no-response";
            bool passedOverall = false, unexpected = false, retryable = false;
            string resp = response?.status ?? "";
            int requiredAssertions = Math.Max(planCase.assertions?.Length ?? 0, (planCase.phases ?? Array.Empty<InputPhase>()).Sum(p => p?.assertions?.Length ?? 0));
            int requiredMeasurements = planCase.measurements?.Length ?? 0;
            var expectedLabels = new List<string>();
            void CollectLabels(RuntimeChecks.Step[] steps)
            {
                if(steps == null) return;
                foreach(var step in steps)
                {
                    string label = step?.label?.Trim();
                    if(!string.IsNullOrEmpty(label) && !expectedLabels.Contains(label) && expectedLabels.Count < MaxAssertionLabels)
                        expectedLabels.Add(label);
                }
            }
            CollectLabels(planCase.assertions);
            foreach(var phase in planCase.phases ?? Array.Empty<InputPhase>()) CollectLabels(phase?.assertions);
            bool hasLabeledEvidence = checks.Any(c => c != null && !string.IsNullOrWhiteSpace(c.label));
            var observedLabels = new HashSet<string>(checks.Where(c => c != null && !string.IsNullOrWhiteSpace(c.label))
                .Select(c => c.label.Trim()), StringComparer.Ordinal);
            string[] missingAssertions = hasLabeledEvidence
                ? expectedLabels.Where(l => !observedLabels.Contains(l)).Take(MaxAssertionLabels).ToArray()
                : Array.Empty<string>();
            if(response == null) { status = "no-response"; retryable = planCase.boundedRetries > 0; }
            else if(resp == "OK")
            {
                bool hasRequiredChecks = checks.Length > 0 && checks.Length >= requiredAssertions &&
                    passed == checks.Length && missingAssertions.Length == 0;
                bool hasRequiredMeasurements = requiredMeasurements == 0 || (invalid == 0 && valid >= requiredMeasurements);
                if(!hasRequiredChecks || !hasRequiredMeasurements)
                {
                    status = "inconclusive";
                    passedOverall = false;
                }
                else { status = "passed"; passedOverall = true; }
            }
            else if(resp == "CANCELLED") status = "cancelled";
            else if(resp == "UNSUPPORTED" || resp == "ERROR") status = "blocked";
            else if(resp == "FAIL" || resp == "PENDING" || resp == "RUNNING")
            {
                status = planCase.expectedFailure ? "expected-failure-observed" : "regression";
                unexpected = !planCase.expectedFailure;
            }
            else status = "unclassified";
            if(response != null && !string.IsNullOrEmpty(cleanup) && cleanup != "full" && cleanup != "unknown")
            {
                status = "cleanup-incomplete";
                unexpected = true; passedOverall = false;
            }
            if(valid + invalid > 0 && invalid > 0 && passedOverall)
            {
                status = "inconclusive";
                passedOverall = false;
            }
            bool finalRetryable = retryable || (!passedOverall && planCase.boundedRetries > 0 &&
                (status == "blocked" || status == "no-response"));
            var checkEvidence = checks.Where(c => c != null).Take(MaxEvidenceChecks)
                .Select(c => new OutcomeCheck {
                    label = Clip(c.label, 120), kind = Clip(c.kind, 80), target = Clip(c.target, 120),
                    detail = Clip(c.detail, 240), passed = c.passed
                }).ToArray();
            var measurementEvidence = measurements.Where(m => m != null).Take(MaxEvidenceMeasurements)
                .Select(m => new OutcomeMeasurement {
                    kind = Clip(m.kind, 80), target = Clip(m.target, 120),
                    reason = Clip(m.reason, 240), valid = m.valid, sampleCount = m.sampleCount
                }).ToArray();
            var outcome = new Outcome {
                caseId = planCase.id, pattern = planCase.pattern, status = status, passed = passedOverall,
                baselineId = planCase.baselineId ?? "", failurePolicy = planCase.failurePolicy ?? "",
                unexpectedFailure = unexpected, expectedFailure = status == "expected-failure-observed",
                retryable = finalRetryable,
                checksPassed = passed, checksFailed = failed, measurementsValid = valid, measurementsInvalid = invalid,
                cleanupOverall = cleanup, evaluatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                assertionLabels = expectedLabels.ToArray(), missingAssertions = missingAssertions,
                checkEvidence = checkEvidence, measurementEvidence = measurementEvidence,
                summary = planCase.pattern + " -> " + status + " (checks " + passed + "/" + checks.Length +
                    ", measurements " + valid + "/" + (valid + invalid) + ", cleanup " + cleanup + ")",
                items = new[] {
                    "outcome.case=" + planCase.id, "outcome.pattern=" + planCase.pattern, "outcome.status=" + status,
                    "outcome.baselineId=" + (planCase.baselineId ?? ""),
                    "outcome.passed=" + (passedOverall ? "true" : "false"),
                    "outcome.expectedFailure=" + (status == "expected-failure-observed" ? "true" : "false"),
                    "outcome.unexpectedFailure=" + (unexpected ? "true" : "false"),
                    "outcome.checks=" + passed + "/" + checks.Length,
                    "outcome.measurements=" + valid + "/" + (valid + invalid),
                    "outcome.missingAssertions=" + missingAssertions.Length,
                    "outcome.evidenceChecks=" + checkEvidence.Length,
                    "outcome.evidenceMeasurements=" + measurementEvidence.Length,
                    "outcome.cleanup=" + cleanup, "outcome.retryable=" + (finalRetryable ? "true" : "false")
                },
                limitations = new[]
                {
                    "Classification consumes one bounded bridge response; it does not re-run input or modify progress.",
                    "Expected failure is policy input, not a substitute for a known regression or external review.",
                    "Cleanup must be full; incomplete cleanup marks the outcome unexpected even when gameplay checks passed.",
                    "Outcome evidence keeps bounded check/measurement summaries only; full evidence stays in the single bridge response and is never replayed."
                }
            };
            return outcome;
        }

        public static void RecordOutcome(Outcome outcome)
        {
            if(outcome == null) return;
            if(History.Count >= MaxHistory) History.RemoveAt(0);
            History.Add(outcome);
        }
        public static void ResetHistory() => History.Clear();
        public static Outcome[] RecentOutcomes() => History.ToArray();

        public static Comparison CompareOutcome(Outcome baseline, Outcome current)
        {
            if(baseline == null || current == null) throw new ArgumentNullException("baseline/current");
            bool identityCompatible = baseline.caseId == current.caseId && baseline.pattern == current.pattern;
            bool baselineCompatible = string.IsNullOrWhiteSpace(baseline.baselineId) ||
                string.IsNullOrWhiteSpace(current.baselineId) || baseline.baselineId == current.baselineId;
            bool compatible = identityCompatible && baselineCompatible;
            var checkRegressions = new List<string>();
            var checkImprovements = new List<string>();
            var measurementRegressions = new List<string>();
            var measurementImprovements = new List<string>();
            if(compatible)
            {
                var currentChecks = (current.checkEvidence ?? Array.Empty<OutcomeCheck>())
                    .Where(c => c != null && !string.IsNullOrWhiteSpace(c.label))
                    .GroupBy(c => c.label.Trim(), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                foreach(var before in (baseline.checkEvidence ?? Array.Empty<OutcomeCheck>())
                    .Where(c => c != null && !string.IsNullOrWhiteSpace(c.label)).Take(MaxEvidenceChecks))
                {
                    string key = before.label.Trim();
                    if(before.passed && currentChecks.TryGetValue(key, out var after) && !after.passed &&
                       !checkRegressions.Contains(key)) checkRegressions.Add(key);
                    if(!before.passed && currentChecks.TryGetValue(key, out after) && after.passed &&
                       !checkImprovements.Contains(key)) checkImprovements.Add(key);
                }
                var currentMeasurements = (current.measurementEvidence ?? Array.Empty<OutcomeMeasurement>())
                    .Where(m => m != null).GroupBy(MeasurementKey).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                foreach(var before in (baseline.measurementEvidence ?? Array.Empty<OutcomeMeasurement>())
                    .Where(m => m != null).Take(MaxEvidenceMeasurements))
                {
                    string key = MeasurementKey(before);
                    if(!currentMeasurements.TryGetValue(key, out var after)) continue;
                    if(before.valid && !after.valid && !measurementRegressions.Contains(key)) measurementRegressions.Add(key);
                    if(!before.valid && after.valid && !measurementImprovements.Contains(key)) measurementImprovements.Add(key);
                }
            }
            var details = new List<string>();
            foreach(var label in checkRegressions.Take(MaxEvidenceChecks)) details.Add("check " + label + " regressed");
            foreach(var label in checkImprovements.Take(MaxEvidenceChecks)) details.Add("check " + label + " improved");
            foreach(var key in measurementRegressions.Take(MaxEvidenceMeasurements)) details.Add("measurement " + key + " regressed");
            foreach(var key in measurementImprovements.Take(MaxEvidenceMeasurements)) details.Add("measurement " + key + " improved");
            foreach(var missing in (current.missingAssertions ?? Array.Empty<string>()).Take(MaxAssertionLabels))
                details.Add("missing assertion " + missing);
            bool regression = compatible && ((baseline.passed && !current.passed) ||
                checkRegressions.Count > 0 || measurementRegressions.Count > 0);
            bool improved = compatible && !regression && ((!baseline.passed && current.passed) ||
                checkImprovements.Count > 0 || measurementImprovements.Count > 0);
            string summary;
            if(!identityCompatible) summary = "Baseline belongs to a different case or pattern and cannot be compared.";
            else if(!baselineCompatible) summary = "Baseline ids " + (baseline.baselineId ?? "") + " and " +
                (current.baselineId ?? "") + " differ and cannot be compared.";
            else summary = baseline.pattern + ": " + baseline.status + " -> " + current.status +
                (regression ? "; regression" : improved ? "; improved" : "; stable");
            return new Comparison {
                caseId = current.caseId, pattern = current.pattern, compatible = compatible,
                baselineId = baseline.baselineId ?? "", currentBaselineId = current.baselineId ?? "",
                baselineCompatible = baselineCompatible,
                baselineStatus = baseline.status, currentStatus = current.status,
                statusChanged = baseline.status != current.status,
                regression = regression, improved = improved,
                checkDelta = current.checksPassed - baseline.checksPassed,
                measurementDelta = current.measurementsValid - baseline.measurementsValid,
                checkRegressions = checkRegressions.Take(MaxEvidenceChecks).ToArray(),
                checkImprovements = checkImprovements.Take(MaxEvidenceChecks).ToArray(),
                measurementRegressions = measurementRegressions.Take(MaxEvidenceMeasurements).ToArray(),
                measurementImprovements = measurementImprovements.Take(MaxEvidenceMeasurements).ToArray(),
                missingAssertions = (current.missingAssertions ?? Array.Empty<string>()).Take(MaxAssertionLabels).ToArray(),
                details = details.Take(MaxItems).ToArray(),
                summary = summary
            };
        }
        private static string MeasurementKey(OutcomeMeasurement m) =>
            Clip(m.kind, 80) + "@" + Clip(m.target, 120);
        private static string Clip(string value, int max)
        {
            if(string.IsNullOrEmpty(value)) return "";
            return value.Length <= max ? value : value.Substring(0, max);
        }

        private static string Hex(object value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "")))
                .Replace("-", "").ToLowerInvariant();
        }
        private static string Hash(string value) => Hex(value);
        private static string Title(string id) => id.Replace('-', ' ').Trim();
        private static string DescribePattern(string id) => id + " generic gameplay verification primitive";
        private static string[] CatalogItems(Catalog c)
        {
            var lines = new List<string> {
                "verificationCatalog.schema=" + c.schema, "verificationCatalog.version=" + c.version,
                "verificationCatalog.suites=" + string.Join(",", c.suites),
                "verificationCatalog.inputPrimitives=" + string.Join(",", c.inputPrimitives),
                "verificationCatalog.measurementKinds=" + string.Join(",", c.measurementKinds),
                "verificationCatalog.patternCount=" + c.patterns.Length
            };
            foreach(var p in c.patterns)
                lines.Add("verificationCatalog.pattern[" + p.id + "]=category=" + p.category + ";phases=" + p.phaseCount +
                    ";measurements=" + p.measurementCount + ";assertions=" + p.assertionCount + ";primitives=" + string.Join("+", p.primitives));
            return lines.ToArray();
        }
    }
}
