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
    // Additive v1.40 scenario catalog. Reuses the existing verification plan,
    // approved virtual-input runner and runtime assertion primitives without
    // altering the legacy twelve-pattern catalog contracts.
    public static class TutorGameplayScenarios
    {
        public const string CatalogSchema = "tutor-gameplay-scenarios-1";
        public const string ScenarioPlanSchema = "tutor-gameplay-scenario-plan-1";
        public const string FixtureComponent = "TutorScenarioFixture";
        public const int MaxCases = 4;

        [Serializable] public class ScenarioInfo
        {
            public string id, title, category, fixtureComponent;
            public string[] tags, prerequisites;
            public int phaseCount, assertionCount, measurementCount;
            public float estimatedDuration;
            public bool multiStage;
        }

        [Serializable] public class Catalog
        {
            public string schema = CatalogSchema, version, generatedUtc, fixtureComponent = FixtureComponent;
            public bool readOnly = true, deterministic = true, bounded = true, requiresApproval = true;
            public bool automaticReplay = false, progressMutation = false;
            public ScenarioInfo[] scenarios;
            public string[] limitations, items;
        }

        private static readonly string[] ScenarioIds =
        {
            "interaction-inventory", "health-damage-heal", "ui-toggle", "gameplay-loop"
        };

        public static Catalog GetCatalog()
        {
            var cases = BuildCases("all", "Player");
            var scenarios = cases.Select(c => new ScenarioInfo {
                id = c.pattern, title = Title(c.pattern), category = c.category, fixtureComponent = FixtureComponent,
                tags = c.tags, prerequisites = c.prerequisites.Select(p => p.id).ToArray(),
                phaseCount = c.phases.Length, assertionCount = c.assertions.Length,
                measurementCount = c.measurements.Length, estimatedDuration = c.estimatedDurationSeconds,
                multiStage = c.pattern == "gameplay-loop"
            }).ToArray();
            var catalog = new Catalog {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                scenarios = scenarios,
                limitations = new[]
                {
                    "Scenarios target the isolated generic TutorScenarioFixture contract; they are reusable verification fixtures, not learner game implementation or project-specific gameplay.",
                    "Fixture state is observed through serialized components and phase or sequence snapshots; no learner progress, save file or network state is read or written.",
                    "A scenario plan is not execution evidence. Execution requires a separately approved input.sequence/input.start request and is never replayed automatically.",
                    "The fixture contract intentionally uses generic actions Interact, Damage, Heal and ToggleUi with simple counters and clamped health; calibrate project scenarios through runtime assertions instead of hardcoding gameplay types."
                }
            };
            var lines = new List<string> {
                "scenarioCatalog.schema=" + catalog.schema,
                "scenarioCatalog.fixtureComponent=" + catalog.fixtureComponent,
                "scenarioCatalog.count=" + catalog.scenarios.Length,
                "scenarioCatalog.readOnly=true;deterministic=true;bounded=true;requiresApproval=true;automaticReplay=false;progressMutation=false"
            };
            foreach(var s in catalog.scenarios)
                lines.Add("scenarioCatalog.scenario[" + s.id + "]=phases=" + s.phaseCount + ";assertions=" + s.assertionCount +
                    ";measurements=" + s.measurementCount + ";estimatedDuration=" + s.estimatedDuration.ToString("F2", CultureInfo.InvariantCulture));
            catalog.items = lines.Take(TutorGameplayVerification.MaxItems).ToArray();
            return catalog;
        }

        public static TutorGameplayVerification.Plan CreatePlan(string scenario = "all", string target = "Player")
        {
            string id = string.IsNullOrWhiteSpace(scenario) ? "all" : scenario.Trim().ToLowerInvariant();
            string tgt = string.IsNullOrWhiteSpace(target) ? "Player" : target.Trim();
            if(tgt.Length > 120) throw new ArgumentException("Scenario target must be <= 120 characters.");
            if(id != "all" && !ScenarioIds.Contains(id))
                throw new ArgumentException("Unknown gameplay scenario: " + id);
            var cases = BuildCases(id, tgt);
            var plan = new TutorGameplayVerification.Plan {
                schema = ScenarioPlanSchema, version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                suite = id, source = "TutorGameplayScenarios", seed = 0, requestedCases = cases.Length,
                boundedRetries = 0, cases = cases, estimatedDurationSeconds = cases.Sum(c => c.estimatedDurationSeconds),
                warnings = cases.Where(c => c.prerequisites.Any(p => !p.satisfied && !p.environmentOnly))
                    .Select(c => c.id + ": " + string.Join(", ", c.prerequisites.Where(p => !p.satisfied && !p.environmentOnly).Select(p => p.id)))
                    .ToArray(),
                limitations = new[]
                {
                    "Read-only plan: creating a scenario plan starts no input and modifies no progress or scene object.",
                    "Execution requires a separately approved input.sequence/input.start request; automaticReplay is false and a completed or cancelled request is never replayed automatically.",
                    "Scenarios require the isolated generic TutorScenarioFixture component and an enabled PlayerInput with a compatible Keyboard&Mouse or keyboard/mouse scheme.",
                    "The fixture is intentionally generic; project gameplay outcomes need project validators or runtime assertions rather than hardcoded classes."
                }
            };
            ValidatePlan(plan);
            var lines = new List<string> {
                "scenario.schema=" + ScenarioPlanSchema,
                "scenario.suite=" + plan.suite,
                "scenario.caseCount=" + plan.cases.Length,
                "scenario.readOnly=true;deterministic=true;progressMutation=false;requiresApproval=true;automaticReplay=false",
                "scenario.estimatedDurationSeconds=" + plan.estimatedDurationSeconds.ToString("F2", CultureInfo.InvariantCulture)
            };
            foreach(var c in plan.cases)
                lines.Add("scenario.case[" + c.pattern + "]=id=" + c.id + ";phases=" + c.phases.Length +
                    ";assertions=" + c.assertions.Length + ";measurements=" + c.measurements.Length +
                    ";fixture=" + FixtureComponent);
            foreach(var w in plan.warnings.Take(8)) lines.Add("scenario.warning=" + w);
            plan.items = lines.Take(TutorGameplayVerification.MaxItems).ToArray();
            return plan;
        }

        private static TutorGameplayVerification.PlanCase[] BuildCases(string scenario, string target)
        {
            var ids = scenario == "all" ? ScenarioIds : new[] {scenario};
            return ids.Select(id => BuildCase(id, target)).ToArray();
        }

        private static TutorGameplayVerification.PlanCase BuildCase(string scenario, string target)
        {
            var phases = new List<InputPhase>();
            var assertions = new List<RuntimeChecks.Step>();
            var measurements = new List<RuntimeMeasurements.Config>();
            void AddPhase(float duration, string label, string[] keys, params RuntimeChecks.Step[] checks)
            {
                var phase = new InputPhase {
                    keys = keys ?? Array.Empty<string>(), duration = duration, label = label,
                    assertions = checks ?? Array.Empty<RuntimeChecks.Step>()
                };
                phases.Add(phase);
                if(checks != null) assertions.AddRange(checks);
            }
            RuntimeChecks.Step Prop(string label, string property, string expected,
                string comparison = null, string baseline = "phase", float tolerance = .01f) =>
                new RuntimeChecks.Step {
                    label = label, kind = "propertyChange", target = target, component = FixtureComponent,
                    property = property, expected = expected, comparison = comparison,
                    baseline = baseline, tolerance = tolerance
                };
            RuntimeChecks.Step State(string label, string property, string expected) =>
                new RuntimeChecks.Step {
                    label = label, kind = "property", target = target, component = FixtureComponent,
                    property = property, expected = expected
                };

            switch(scenario)
            {
                case "interaction-inventory":
                    AddPhase(.3f, "interact once", new[] {"E"},
                        Prop("Interaction count increments", "interactionCount", "changed"),
                        Prop("Inventory increments by one", "inventoryCount", "1", "eq"),
                        Prop("Door state toggles", "doorOpen", "changed"));
                    AddPhase(.25f, "release and settle interaction", Array.Empty<string>(),
                        Prop("Interaction count stays stable after release", "interactionCount", "unchanged"),
                        State("Inventory settled at one", "inventoryCount", "1"));
                    break;
                case "health-damage-heal":
                    AddPhase(.3f, "damage once", new[] {"H"},
                        Prop("Damage reduces health by 25", "health", "-25", "eq"),
                        Prop("Damage event increments", "damageEvents", "1", "eq"));
                    AddPhase(.25f, "release and settle damage", Array.Empty<string>(),
                        Prop("Health stays unchanged after damage release", "health", "unchanged"),
                        State("Health settled at 75", "health", "75"));
                    AddPhase(.3f, "heal once", new[] {"J"},
                        Prop("Heal restores health by 10", "health", "10", "eq"),
                        Prop("Heal event increments", "healEvents", "1", "eq"));
                    AddPhase(.25f, "release and settle heal", Array.Empty<string>(),
                        Prop("Health stays unchanged after heal release", "health", "unchanged"),
                        State("Health settled at 85", "health", "85"));
                    break;
                case "ui-toggle":
                    AddPhase(.3f, "toggle UI visible", new[] {"U"},
                        Prop("UI visibility toggles on", "uiVisible", "changed"),
                        Prop("UI event increments", "uiEvents", "1", "eq"));
                    AddPhase(.25f, "release and settle UI on", Array.Empty<string>(),
                        Prop("UI visibility stays unchanged after release", "uiVisible", "unchanged"),
                        State("UI visible is true", "uiVisible", "true"));
                    AddPhase(.3f, "toggle UI hidden", new[] {"U"},
                        Prop("UI visibility toggles off", "uiVisible", "changed"),
                        Prop("Second UI event increments", "uiEvents", "1", "eq"));
                    AddPhase(.25f, "release and settle UI off", Array.Empty<string>(),
                        Prop("UI visibility stays unchanged after second release", "uiVisible", "unchanged"),
                        State("UI visible is false", "uiVisible", "false"));
                    break;
                case "gameplay-loop":
                    AddPhase(.45f, "walk into loop", new[] {"W"},
                        new RuntimeChecks.Step {
                            label = "Gameplay loop movement occurred", kind = "movement", target = target,
                            distance = .1f, maxDistance = 5f, tolerance = .05f,
                            direction = Vector3.forward, directionTolerance = 25f
                        });
                    AddPhase(.3f, "interact in loop", new[] {"E"},
                        Prop("Loop interaction count increments", "interactionCount", "changed"),
                        Prop("Loop inventory increments by one", "inventoryCount", "1", "eq"),
                        Prop("Loop door state toggles", "doorOpen", "changed"));
                    AddPhase(.2f, "release interaction in loop", Array.Empty<string>(),
                        Prop("Loop interaction count stays stable after release", "interactionCount", "unchanged"));
                    AddPhase(.3f, "damage in loop", new[] {"H"},
                        Prop("Loop damage reduces health by 25", "health", "-25", "eq"),
                        Prop("Loop damage event increments", "damageEvents", "1", "eq"));
                    AddPhase(.15f, "release damage in loop", Array.Empty<string>(),
                        Prop("Loop health stays unchanged after damage release", "health", "unchanged"));
                    AddPhase(.3f, "heal in loop", new[] {"J"},
                        Prop("Loop heal restores health by 10", "health", "10", "eq"),
                        Prop("Loop heal event increments", "healEvents", "1", "eq"));
                    AddPhase(.15f, "release heal in loop", Array.Empty<string>(),
                        Prop("Loop health stays unchanged after heal release", "health", "unchanged"));
                    AddPhase(.3f, "toggle UI in loop", new[] {"U"},
                        Prop("Loop UI visibility toggles on", "uiVisible", "changed"),
                        Prop("Loop UI event increments", "uiEvents", "1", "eq"));
                    AddPhase(.25f, "release loop and verify sequence totals", Array.Empty<string>(),
                        Prop("Net interaction count is one", "interactionCount", "1", "eq", "sequence"),
                        Prop("Net inventory count is one", "inventoryCount", "1", "eq", "sequence"),
                        Prop("Net health loss is fifteen", "health", "-15", "eq", "sequence"),
                        Prop("Net damage event is one", "damageEvents", "1", "eq", "sequence"),
                        Prop("Net heal event is one", "healEvents", "1", "eq", "sequence"),
                        Prop("Net UI event is one", "uiEvents", "1", "eq", "sequence"),
                        State("Door remains open after loop", "doorOpen", "true"),
                        State("UI remains visible after loop", "uiVisible", "true"));
                    measurements.Add(new RuntimeMeasurements.Config {kind = "displacement", target = target});
                    break;
                default:
                    throw new ArgumentException("Unknown gameplay scenario: " + scenario);
            }
            float estimated = phases.Sum(p => p.duration);
            string category = scenario == "gameplay-loop" ? "multi-stage" : "state-change";
            string id = Hash(scenario + "|" + target + "|0|0|False|none").Substring(0, 16);
            var result = new TutorGameplayVerification.PlanCase {
                id = id, pattern = scenario, label = Title(scenario), target = target, category = category,
                seed = 0, boundedRetries = 0, expectedFailure = false, baselineId = "none", failurePolicy = "strict",
                phases = phases.ToArray(), measurements = measurements.ToArray(), assertions = assertions.ToArray(),
                prerequisites = Prerequisites(target, scenario),
                tags = new[] {category, "generic-fixture", "strict"},
                primitiveCoverage = measurements.Count > 0
                    ? new[] {"keyboard-hold", "keyboard-release", "sustained-phase"}
                    : new[] {"keyboard-hold", "keyboard-release"},
                parametersJson = "{\"target\":\"" + target.Replace("\"", "") + "\",\"fixture\":\"" + FixtureComponent + "\",\"seed\":0}",
                estimatedDurationSeconds = estimated,
                timeoutSeconds = Mathf.Clamp(estimated * 4f + 5f, 8f, 60f)
            };
            result.items = new[] {
                "case=" + result.id, "scenario=" + scenario, "category=" + category, "target=" + target,
                "fixture=" + FixtureComponent, "phases=" + result.phases.Length,
                "assertions=" + result.assertions.Length, "measurements=" + result.measurements.Length,
                "requiresApproval=true", "automaticReplay=false", "progressMutation=false",
                "estimatedDurationSeconds=" + estimated.ToString("F2", CultureInfo.InvariantCulture)
            };
            result.limitations = new[] {
                "Requires the isolated generic TutorScenarioFixture component on the target in Play Mode with an enabled PlayerInput and compatible keyboard/mouse scheme.",
                "Execution is approved-only and single-consumption; no automatic retry or replay occurs after completion, timeout or cancellation.",
                "Phase and sequence snapshots read only serialized fixture fields; they do not read or write learner progress or save files."
            };
            return result;
        }

        private static TutorGameplayVerification.PrerequisiteCheck[] Prerequisites(string target, string scenario)
        {
            var list = new List<TutorGameplayVerification.PrerequisiteCheck>();
            bool input = VirtualInput.Available;
            list.Add(new TutorGameplayVerification.PrerequisiteCheck {id = "input-system", satisfied = input, environmentOnly = false,
                detail = input ? "VirtualInput/GameplayTakes registered." : "Optional Input System support is unavailable."});
            bool playing = EditorApplication.isPlaying;
            list.Add(new TutorGameplayVerification.PrerequisiteCheck {id = "playmode", satisfied = playing, environmentOnly = true,
                detail = playing ? "Play Mode is active." : "Plan is valid; execution requires Play Mode."});
            GameObject found = null;
            string targetDetail = "";
            try { found = RuntimeChecks.Resolve(target); targetDetail = "Resolved " + found.name + "."; }
            catch(Exception e) { targetDetail = e.Message; }
            list.Add(new TutorGameplayVerification.PrerequisiteCheck {id = "target", satisfied = found != null, environmentOnly = false, detail = targetDetail});
            bool fixture = found != null && found.GetComponents<Component>()
                .Any(c => c != null && c.GetType().Name == FixtureComponent);
            list.Add(new TutorGameplayVerification.PrerequisiteCheck {id = "fixture-component", satisfied = fixture, environmentOnly = false,
                detail = fixture ? FixtureComponent + " found on the target." :
                    found == null ? "Target missing." : "Target needs the isolated generic " + FixtureComponent + " component."});
            Type playerInputType = Type.GetType("UnityEngine.InputSystem.PlayerInput, Unity.InputSystem");
            Behaviour playerInput = found != null && playerInputType != null ? found.GetComponent(playerInputType) as Behaviour : null;
            bool hasPlayerInput = playerInput != null && playerInput.enabled;
            list.Add(new TutorGameplayVerification.PrerequisiteCheck {id = "player-input", satisfied = hasPlayerInput, environmentOnly = false,
                detail = hasPlayerInput ? "PlayerInput component found on the target." :
                    found == null ? "Target missing." : "Approved virtual-input execution requires an enabled PlayerInput on the target."});
            if(scenario == "gameplay-loop")
            {
                bool actor = found != null && (found.GetComponent<CharacterController>() != null ||
                    found.GetComponent<Rigidbody>() != null || found.GetComponent<Rigidbody2D>() != null);
                list.Add(new TutorGameplayVerification.PrerequisiteCheck {id = "actor-motion", satisfied = actor, environmentOnly = false,
                    detail = actor ? "CharacterController/Rigidbody component found." : "Target has no CharacterController or Rigidbody."});
            }
            list.Add(new TutorGameplayVerification.PrerequisiteCheck {id = "cleanup-contract", satisfied = true, environmentOnly = true,
                detail = "The approved sequence runner restores devices, settings, background behavior and checks independentRestoration."});
            return list.ToArray();
        }

        public static void ValidatePlan(TutorGameplayVerification.Plan plan)
        {
            if(plan == null || plan.cases == null || plan.cases.Length == 0 || plan.cases.Length > MaxCases)
                throw new ArgumentException("Gameplay scenario plan must contain 1-" + MaxCases + " cases.");
            if(plan.schema != ScenarioPlanSchema) throw new ArgumentException("Invalid gameplay scenario plan schema.");
            foreach(var c in plan.cases)
            {
                if(c == null || !ScenarioIds.Contains(c.pattern))
                    throw new ArgumentException("Invalid gameplay scenario case.");
                if(!c.readOnlyPlan || !c.cleanupRequired || !c.deterministic)
                    throw new ArgumentException("Gameplay scenario case must be read-only, deterministic and cleanup-required.");
                VirtualInput.Validate(c.phases, c.measurements);
                if(c.measurements != null && c.measurements.Length > 0)
                {
                    if(c.measurements.Length > RuntimeMeasurements.MaxConfigs) throw new ArgumentException("Too many measurements.");
                    RuntimeMeasurements.Validate(c.measurements);
                }
                if(c.phases.Sum(p => p.duration) > 20f) throw new ArgumentException("Case duration exceeds 20 seconds: " + c.pattern);
                foreach(var p in c.phases)
                    if(p.assertions != null && p.assertions.Length > 0) RuntimeChecks.Validate(p.assertions);
                if(c.assertions != null && c.assertions.Length > 0) RuntimeChecks.Validate(c.assertions);
            }
        }

        private static string Hash(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? "")))
                .Replace("-", "").ToLowerInvariant();
        }
        private static string Title(string id) => id.Replace('-', ' ').Trim();
    }
}
