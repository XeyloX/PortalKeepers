using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TutorStudy.Tests
{
    public class ScenarioProbe : MonoBehaviour
    {
        public int interactionCount;
        public float health = 100f;
        public bool uiVisible;
    }

    public sealed class TutorV140GameplayScenarioRegression
    {
        [Test]
        public void ScenarioCatalogAndPlansAreDeterministicBoundedReadOnlyAndFixtureGated()
        {
            var catalog = TutorGameplayScenarios.GetCatalog();
            Assert.AreEqual(TutorGameplayScenarios.CatalogSchema, catalog.schema);
            Assert.IsTrue(catalog.readOnly);
            Assert.IsTrue(catalog.deterministic);
            Assert.IsTrue(catalog.bounded);
            Assert.IsTrue(catalog.requiresApproval);
            Assert.IsFalse(catalog.automaticReplay);
            Assert.IsFalse(catalog.progressMutation);
            Assert.AreEqual("TutorScenarioFixture", catalog.fixtureComponent);
            CollectionAssert.AreEquivalent(
                new[] { "interaction-inventory", "health-damage-heal", "ui-toggle", "gameplay-loop" },
                catalog.scenarios.Select(s => s.id).ToArray());
            foreach (var scenario in catalog.scenarios)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(scenario.title));
                Assert.AreEqual(TutorGameplayScenarios.FixtureComponent, scenario.fixtureComponent);
                Assert.Greater(scenario.phaseCount, 0);
                Assert.Greater(scenario.assertionCount, 0);
                Assert.LessOrEqual(scenario.estimatedDuration, 20f);
            }
            Assert.IsTrue(catalog.scenarios.Single(s => s.id == "gameplay-loop").multiStage);

            var first = TutorGameplayScenarios.CreatePlan("all", "Player");
            var second = TutorGameplayScenarios.CreatePlan("all", "Player");
            Assert.AreEqual(TutorGameplayScenarios.ScenarioPlanSchema, first.schema);
            Assert.IsTrue(first.readOnly);
            Assert.IsTrue(first.deterministic);
            Assert.IsFalse(first.progressMutation);
            Assert.AreEqual(4, first.cases.Length);
            CollectionAssert.AreEqual(first.cases.Select(c => c.id).ToArray(), second.cases.Select(c => c.id).ToArray());
            CollectionAssert.AreEqual(first.cases.Select(c => c.parametersJson).ToArray(), second.cases.Select(c => c.parametersJson).ToArray());
            Assert.IsTrue(first.items.Any(line => line.Contains("automaticReplay=false")));
            Assert.IsTrue(first.limitations.Any(line => line.Contains("approved")));

            foreach (var c in first.cases)
            {
                TutorGameplayScenarios.ValidatePlan(new TutorGameplayVerification.Plan {
                    schema = first.schema, version = first.version, suite = first.suite, cases = new[] { c }
                });
                Assert.LessOrEqual(c.estimatedDurationSeconds, 20f);
                Assert.Greater(c.phases.Length, 1, c.pattern + " should be multi-phase");
                Assert.Greater(c.assertions.Length, 0);
                Assert.IsTrue(c.assertions.Any(a => a.kind == "propertyChange"), c.pattern + " needs state/event assertions");
                Assert.IsTrue(c.phases.Any(p => p.assertions != null && p.assertions.Length > 0), c.pattern + " needs phase-local assertions");
                Assert.IsTrue(c.prerequisites.Any(p => p.id == "fixture-component"), c.pattern + " needs fixture prerequisite");
                Assert.IsTrue(c.prerequisites.Any(p => p.id == "cleanup-contract" && p.satisfied && p.environmentOnly));
                Assert.IsTrue(c.cleanupRequired && c.readOnlyPlan && c.deterministic);
                Assert.IsTrue(c.tags.Contains("generic-fixture"));
            }
            var loop = first.cases.Single(c => c.pattern == "gameplay-loop");
            CollectionAssert.IsSubsetOf(new[] { "W", "E", "H", "J", "U" },
                loop.phases.SelectMany(p => p.keys ?? Array.Empty<string>()).Distinct().ToArray());
            Assert.IsTrue(loop.measurements.Any(m => m.kind == "displacement"));
            Assert.IsTrue(loop.assertions.Any(a => a.baseline == "sequence"));
            Assert.IsTrue(loop.phases.Any(p => p.assertions != null &&
                p.assertions.Any(a => a.kind == "movement")));

            var single = TutorGameplayScenarios.CreatePlan("health-damage-heal", "Player");
            Assert.AreEqual(1, single.cases.Length);
            Assert.AreEqual("health-damage-heal", single.cases[0].pattern);
            Assert.Throws<ArgumentException>(() => TutorGameplayScenarios.CreatePlan("missing-scenario", "Player"));
            Assert.Throws<ArgumentException>(() => TutorGameplayScenarios.CreatePlan("all", new string('x', 121)));
        }

        [Test]
        public void PropertyChangeAssertionsEvaluatePhaseAndSequenceBaselines()
        {
            var go = new GameObject("ScenarioProbe");
            try
            {
                var probe = go.AddComponent<ScenarioProbe>();
                var capture = new RuntimeChecks.Step {
                    label = "capture", kind = "propertyChange", target = "ScenarioProbe",
                    component = "ScenarioProbe", property = "interactionCount", expected = "changed"
                };
                Assert.IsFalse(string.IsNullOrWhiteSpace(RuntimeChecks.PropertyBaselineKey(capture)));
                Assert.IsTrue(RuntimeChecks.TryCaptureProperty(capture, out var initial, out var detail));
                Assert.IsTrue(initial.StartsWith("int:"), initial);
                Assert.IsTrue(detail.Contains("interactionCount"), detail);

                probe.interactionCount = 2;
                var changed = RuntimeChecks.Evaluate(capture, new RuntimeChecks.Context {
                    PropertyBaseline = step => initial
                });
                Assert.IsTrue(changed.passed, changed.detail);
                Assert.AreEqual("propertychange", changed.kind);
                Assert.AreEqual("ScenarioProbe", changed.component);

                var unchanged = RuntimeChecks.Evaluate(new RuntimeChecks.Step {
                    label = "still", kind = "propertyChange", target = "ScenarioProbe",
                    component = "ScenarioProbe", property = "interactionCount", expected = "unchanged"
                }, new RuntimeChecks.Context { PropertyBaseline = step => "int:2" });
                Assert.IsTrue(unchanged.passed, unchanged.detail);

                probe.health = 85f;
                var health = new RuntimeChecks.Step {
                    label = "net health", kind = "propertyChange", target = "ScenarioProbe",
                    component = "ScenarioProbe", property = "health", expected = "-15",
                    comparison = "eq", baseline = "sequence", tolerance = .01f
                };
                var net = RuntimeChecks.Evaluate(health, new RuntimeChecks.Context {
                    SequencePropertyBaseline = step => "float:100"
                });
                Assert.IsTrue(net.passed, net.detail);
                Assert.AreEqual("eq -15", net.expected);
                Assert.IsTrue(net.actual.Contains("-15") || net.actual.Contains("85"), net.actual);

                var wrong = RuntimeChecks.Evaluate(health, new RuntimeChecks.Context {
                    SequencePropertyBaseline = step => "float:100"
                });
                Assert.IsTrue(wrong.passed);

                var missing = RuntimeChecks.Evaluate(health, new RuntimeChecks.Context());
                Assert.IsFalse(missing.passed);
                Assert.IsTrue(missing.detail.ToLowerInvariant().Contains("baseline"), missing.detail);

                var wrongDelta = RuntimeChecks.Evaluate(new RuntimeChecks.Step {
                    label = "wrong", kind = "propertyChange", target = "ScenarioProbe",
                    component = "ScenarioProbe", property = "health", expected = "-25",
                    comparison = "eq", baseline = "sequence", tolerance = .01f
                }, new RuntimeChecks.Context { SequencePropertyBaseline = step => "float:100" });
                Assert.IsFalse(wrongDelta.passed);

                var range = RuntimeChecks.Evaluate(new RuntimeChecks.Step {
                    label = "range", kind = "propertyChange", target = "ScenarioProbe",
                    component = "ScenarioProbe", property = "interactionCount", expected = "1",
                    comparison = "between", distance = 3, baseline = "sequence", tolerance = .01f
                }, new RuntimeChecks.Context { SequencePropertyBaseline = step => "int:0" });
                Assert.IsTrue(range.passed, range.detail);

                Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[] { new RuntimeChecks.Step {
                    kind = "propertyChange", target = "ScenarioProbe", component = "ScenarioProbe", expected = "changed"
                } }));
                Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[] { new RuntimeChecks.Step {
                    kind = "propertyChange", target = "ScenarioProbe", component = "ScenarioProbe",
                    property = "health", expected = "-10", comparison = "bogus"
                } }));
                var missingProperty = RuntimeChecks.Evaluate(new RuntimeChecks.Step {
                    kind = "propertyChange", target = "ScenarioProbe", component = "ScenarioProbe",
                    property = "notAField", expected = "changed"
                }, new RuntimeChecks.Context { PropertyBaseline = step => "int:0" });
                Assert.IsFalse(missingProperty.passed);
                Assert.IsTrue(missingProperty.detail.Contains("notAField") || missingProperty.detail.ToLowerInvariant().Contains("property"),
                    missingProperty.detail);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void ClassificationReportsMissingAssertionLabelsWhenLabeledEvidenceIsPresent()
        {
            var planCase = new TutorGameplayVerification.PlanCase {
                id = "case-label", pattern = "scenario-label", baselineId = "baseline-a",
                assertions = new[] {
                    new RuntimeChecks.Step { label = "state changed", kind = "propertyChange" }
                },
                phases = new[] {
                    new InputPhase {
                        duration = .2f, label = "interact",
                        assertions = new[] {
                            new RuntimeChecks.Step { label = "inventory increased", kind = "propertyChange" }
                        }
                    }
                }
            };
            var partial = new LocalBridge.Response {
                status = "OK", cleanup = new CleanupReport { overall = "full" },
                checks = new[] {
                    new RuntimeChecks.Check { label = "state changed", passed = true },
                    new RuntimeChecks.Check { label = "unrelated check", passed = true }
                }
            };
            var missing = TutorGameplayVerification.Classify(planCase, partial);
            Assert.AreEqual("inconclusive", missing.status);
            Assert.IsFalse(missing.passed);
            Assert.AreEqual("baseline-a", missing.baselineId);
            CollectionAssert.Contains(missing.missingAssertions, "inventory increased");
            Assert.AreEqual(2, missing.checkEvidence.Length);
            Assert.AreEqual("state changed", missing.checkEvidence[0].label);
            Assert.IsTrue(missing.checkEvidence[0].passed);

            var complete = new LocalBridge.Response {
                status = "OK", cleanup = new CleanupReport { overall = "full" },
                checks = new[] {
                    new RuntimeChecks.Check { label = "state changed", passed = true },
                    new RuntimeChecks.Check { label = "inventory increased", passed = true }
                }
            };
            var passed = TutorGameplayVerification.Classify(planCase, complete);
            Assert.AreEqual("passed", passed.status);
            Assert.IsTrue(passed.passed);
            Assert.AreEqual(0, passed.missingAssertions.Length);

            var unlabeled = new LocalBridge.Response {
                status = "OK", cleanup = new CleanupReport { overall = "full" },
                checks = new[] {
                    new RuntimeChecks.Check { passed = true },
                    new RuntimeChecks.Check { passed = true }
                }
            };
            var legacy = TutorGameplayVerification.Classify(planCase, unlabeled);
            Assert.AreEqual("passed", legacy.status, "Unlabeled legacy evidence keeps count-based classification.");
            Assert.AreEqual(0, legacy.missingAssertions.Length);
        }

        [Test]
        public void OutcomeEvidenceIsBoundedAndBaselineComparisonDetectsCheckAndMeasurementRegressions()
        {
            var planCase = new TutorGameplayVerification.PlanCase {
                id = "case-r", pattern = "scenario-r", baselineId = "known-good",
                boundedRetries = 0,
                phases = new[] {
                    new InputPhase {
                        duration = .2f, label = "phase",
                        assertions = new[] {
                            new RuntimeChecks.Step { label = "check-a", kind = "propertyChange" },
                            new RuntimeChecks.Step { label = "check-b", kind = "propertyChange" }
                        }
                    }
                },
                measurements = new[] {
                    new RuntimeMeasurements.Config { kind = "displacement", target = "Player" }
                }
            };
            var checks = new[] {
                new RuntimeChecks.Check { label = "check-a", kind = "propertyChange", passed = true },
                new RuntimeChecks.Check { label = "check-b", kind = "propertyChange", passed = true }
            };
            var measurements = new[] {
                new RuntimeMeasurements.Result { kind = "displacement", target = "Player", valid = true, maximum = .5f, sampleCount = 4 }
            };
            var baseline = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "OK", cleanup = new CleanupReport { overall = "full" },
                checks = checks, measurements = measurements
            });
            Assert.AreEqual("passed", baseline.status);
            Assert.AreEqual("known-good", baseline.baselineId);
            Assert.AreEqual(2, baseline.checkEvidence.Length);
            Assert.AreEqual(1, baseline.measurementEvidence.Length);
            Assert.IsTrue(baseline.measurementEvidence[0].valid);

            var failed = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "FAIL", cleanup = new CleanupReport { overall = "full" },
                checks = new[] {
                    new RuntimeChecks.Check { label = "check-a", kind = "propertyChange", passed = true },
                    new RuntimeChecks.Check { label = "check-b", kind = "propertyChange", passed = false, detail = "state did not change" }
                },
                measurements = measurements
            });
            Assert.AreEqual("regression", failed.status);
            Assert.IsTrue(failed.unexpectedFailure);
            Assert.IsTrue(failed.items.Contains("outcome.retryable=false"), string.Join(";", failed.items));
            var checkCompare = TutorGameplayVerification.CompareOutcome(baseline, failed);
            Assert.IsTrue(checkCompare.compatible);
            Assert.IsTrue(checkCompare.baselineCompatible);
            Assert.IsTrue(checkCompare.regression);
            CollectionAssert.Contains(checkCompare.checkRegressions, "check-b");
            Assert.IsTrue(checkCompare.details.Any(d => d.Contains("check-b")));

            var invalidMeasurement = new[] {
                new RuntimeMeasurements.Result { kind = "displacement", target = "Player", valid = false, reason = "No samples were collected." }
            };
            var measurementRegressed = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "OK", cleanup = new CleanupReport { overall = "full" },
                checks = checks, measurements = invalidMeasurement
            });
            Assert.AreEqual("inconclusive", measurementRegressed.status);
            var measurementCompare = TutorGameplayVerification.CompareOutcome(baseline, measurementRegressed);
            Assert.IsTrue(measurementCompare.regression);
            Assert.IsTrue(measurementCompare.measurementRegressions.Any(m => m.Contains("displacement")));

            var otherBaselineCase = new TutorGameplayVerification.PlanCase {
                id = planCase.id, pattern = planCase.pattern, baselineId = "other-baseline",
                phases = planCase.phases, measurements = planCase.measurements
            };
            var otherBaseline = TutorGameplayVerification.Classify(otherBaselineCase, new LocalBridge.Response {
                status = "OK", cleanup = new CleanupReport { overall = "full" },
                checks = checks, measurements = measurements
            });
            var incompatible = TutorGameplayVerification.CompareOutcome(baseline, otherBaseline);
            Assert.IsFalse(incompatible.compatible);
            Assert.IsFalse(incompatible.baselineCompatible);
            Assert.IsTrue(incompatible.summary.Contains("cannot be compared"), incompatible.summary);

            var manyChecks = Enumerable.Range(0, 60)
                .Select(i => new RuntimeChecks.Check { label = "extra-" + i, passed = true }).ToArray();
            var manyMeasurements = Enumerable.Range(0, 30)
                .Select(i => new RuntimeMeasurements.Result { kind = "kind-" + i, target = "Player", valid = true }).ToArray();
            var broadPlan = new TutorGameplayVerification.PlanCase {
                id = "case-bounded", pattern = "scenario-bounded",
                assertions = new[] { new RuntimeChecks.Step { label = "check-a", kind = "propertyChange" } }
            };
            var bounded = TutorGameplayVerification.Classify(broadPlan, new LocalBridge.Response {
                status = "OK", cleanup = new CleanupReport { overall = "full" },
                checks = manyChecks, measurements = manyMeasurements
            });
            Assert.LessOrEqual(bounded.checkEvidence.Length, TutorGameplayVerification.MaxEvidenceChecks);
            Assert.LessOrEqual(bounded.measurementEvidence.Length, TutorGameplayVerification.MaxEvidenceMeasurements);
            Assert.AreEqual(TutorGameplayVerification.MaxEvidenceChecks, bounded.checkEvidence.Length);
            Assert.AreEqual(TutorGameplayVerification.MaxEvidenceMeasurements, bounded.measurementEvidence.Length);
        }
    }
}
