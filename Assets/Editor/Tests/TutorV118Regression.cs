using System;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV118Regression
    {
        [Test]
        public void VerificationCatalogAndPlansAreDeterministicBoundedAndReadOnly()
        {
            var catalog = TutorGameplayVerification.GetCatalog();
            Assert.AreEqual("tutor-verification-catalog-1", catalog.schema);
            Assert.AreEqual(LocalBridge.Version, catalog.version);
            Assert.IsTrue(catalog.readOnly && catalog.deterministic && catalog.bounded);
            Assert.AreEqual(5, catalog.suites.Length);
            Assert.AreEqual(12, catalog.patterns.Length);
            Assert.IsTrue(catalog.inputPrimitives.Contains("keyboard-hold"));
            Assert.IsTrue(catalog.inputPrimitives.Contains("mouse-delta"));
            Assert.IsTrue(catalog.inputPrimitives.Contains("gamepad-stick"));
            Assert.IsTrue(catalog.inputPrimitives.Contains("touch-contact"));
            Assert.IsTrue(catalog.measurementKinds.Contains("displacement"));
            Assert.IsTrue(catalog.measurementKinds.Contains("landingTime"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "jump-arc" && p.category == "jump"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "camera-orbit" && p.category == "camera"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "mouse-drag-scroll" && p.category == "input"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "gamepad-move" && p.category == "input"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "gamepad-jump" && p.category == "input"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "touch-drag-look" && p.category == "input"));
            Assert.IsTrue(catalog.limitations.Any(l => l.Contains("not execution evidence")));
            Assert.IsTrue(catalog.items.Any(i => i.StartsWith("verificationCatalog.schema=", StringComparison.Ordinal)));
            Assert.IsTrue(catalog.items.Any(i => i.StartsWith("verificationCatalog.pattern[jump-arc]=", StringComparison.Ordinal)));

            var plan = TutorGameplayVerification.CreatePlan("locomotion", "", "Player", 42, 1, false, "baseline-a");
            Assert.AreEqual("tutor-verification-plan-1", plan.schema);
            Assert.IsTrue(plan.readOnly && plan.deterministic && plan.bounded && !plan.progressMutation);
            Assert.AreEqual("locomotion", plan.suite);
            Assert.AreEqual(4, plan.cases.Length);
            Assert.AreEqual(42, plan.seed);
            Assert.AreEqual(1, plan.boundedRetries);
            Assert.IsTrue(plan.cases.All(c => c.id.Length == 16 && c.readOnlyPlan && c.cleanupRequired && c.timeoutSeconds >= 8f));
            Assert.IsTrue(plan.cases.All(c => c.deterministic && c.baselineId == "baseline-a"));
            TutorGameplayVerification.ValidatePlan(plan);
            Assert.IsTrue(plan.cases.All(c => c.phases.All(p => p.duration > 0f)));

            var again = TutorGameplayVerification.CreatePlan("locomotion", "", "Player", 42, 1, false, "baseline-a");
            CollectionAssert.AreEqual(plan.cases.Select(c => c.id).ToArray(), again.cases.Select(c => c.id).ToArray());
            CollectionAssert.AreEqual(plan.cases.Select(c => c.parametersJson).ToArray(), again.cases.Select(c => c.parametersJson).ToArray());
            var reseeded = TutorGameplayVerification.CreatePlan("locomotion", "", "Player", 43, 1, false, "baseline-a");
            Assert.IsFalse(plan.cases.Select(c => c.id).SequenceEqual(reseeded.cases.Select(c => c.id)));
            Assert.IsFalse(plan.cases.Select(c => c.parametersJson).SequenceEqual(reseeded.cases.Select(c => c.parametersJson)));

            var jump = TutorGameplayVerification.CreatePlan("jump", "jump-arc", "Player", 0, 5, true, "known-broken");
            Assert.AreEqual(1, jump.cases.Length);
            Assert.AreEqual(2, jump.boundedRetries, "Retries must be clamped to the configured bound.");
            Assert.IsTrue(jump.cases[0].expectedFailure);
            Assert.AreEqual("expected-failure", jump.cases[0].failurePolicy);
            Assert.IsTrue(jump.cases[0].assertions.Any(a => a.kind == "grounded"));
            Assert.IsTrue(jump.cases[0].measurements.Any(m => m.kind == "jumpHeight"));
            Assert.IsTrue(jump.cases[0].prerequisites.Any(p => p.id == "cleanup-contract" && p.environmentOnly));

            var all = TutorGameplayVerification.CreatePlan("all", "", "Player", 7, 0, false, "none");
            Assert.AreEqual(12, all.cases.Length);
            Assert.IsTrue(all.cases.All(c => c.phases.Length > 0 && c.measurements.Length > 0 && c.assertions.Length > 0));
            Assert.IsTrue(all.cases.Any(c => c.phases.Any(p => p.buttons != null && p.buttons.Contains("left"))));
            Assert.IsTrue(all.cases.Any(c => c.phases.Any(p => p.dx != 0f && p.scroll != 0f)));
            Assert.IsTrue(all.cases.Any(c => c.phases.Any(p => p.gamepadButtons != null && p.gamepadButtons.Contains("south"))));
            Assert.IsTrue(all.cases.Any(c => c.phases.Any(p => p.touches != null && p.touches.Length > 0)));
            Assert.Throws<ArgumentException>(() => TutorGameplayVerification.CreatePlan("nope"));
            Assert.Throws<ArgumentException>(() => TutorGameplayVerification.CreatePlan("locomotion", "jump-arc"));
            Assert.Throws<ArgumentException>(() => TutorGameplayVerification.CreatePlan("locomotion", "", "Player", -1));
            Assert.Throws<ArgumentException>(() => TutorGameplayVerification.CreatePlan("locomotion", "", new string('x', 121)));

            Assert.IsTrue(LocalBridge.IsReadOnly("verification.catalog"));
            Assert.IsTrue(LocalBridge.IsReadOnly("verification.plan"));
            var catalogResponse = LocalBridge.Inspect(new LocalBridge.Request {id = "v118-catalog", action = "verification.catalog"});
            Assert.AreEqual("OK", catalogResponse.status, catalogResponse.detail);
            Assert.IsNotNull(catalogResponse.verificationCatalog);
            Assert.AreEqual(catalog.schema, catalogResponse.verificationCatalog.schema);
            Assert.IsNotNull(catalogResponse.evidence);
            var planResponse = LocalBridge.Inspect(new LocalBridge.Request {id = "v118-plan", action = "verification.plan", suite = "jump", pattern = "coyote-buffer", target = "Player", seed = 3, retries = 1, expectedFailure = true, baseline = "known-baseline"});
            Assert.AreEqual("OK", planResponse.status, planResponse.detail);
            Assert.IsNotNull(planResponse.verification);
            Assert.AreEqual("tutor-verification-plan-1", planResponse.verification.schema);
            Assert.IsTrue(planResponse.verification.readOnly && !planResponse.verification.progressMutation);
            Assert.AreEqual("jump", planResponse.verification.suite);
            Assert.AreEqual(3, planResponse.verification.seed);
            Assert.AreEqual(1, planResponse.verification.cases.Length);
            Assert.AreEqual("coyote-buffer", planResponse.verification.cases[0].pattern);
            Assert.AreEqual("known-baseline", planResponse.verification.cases[0].baselineId);
            Assert.IsTrue(planResponse.verification.cases[0].expectedFailure);
            Assert.IsTrue(planResponse.items.Any(i => i.StartsWith("verification.case[coyote-buffer]=", StringComparison.Ordinal)));
            var trust = TutorAutomation.LoadTrust();
            string serialized = JsonUtility.ToJson(planResponse);
            if(trust != null && !string.IsNullOrEmpty(trust.trustKey))
                Assert.IsFalse(serialized.Contains(trust.trustKey), "Verification response must not expose trust credentials.");
        }

        [Test]
        public void OutcomeClassificationComparisonAndBoundedHistoryWork()
        {
            var planCase = new TutorGameplayVerification.PlanCase {
                id = "case-a", pattern = "walk-forward", boundedRetries = 1,
                assertions = new[] {new RuntimeChecks.Step {label = "evidence", kind = "position", target = "Player"}},
                measurements = new[] {new RuntimeMeasurements.Config {kind = "displacement", target = "Player"}}
            };
            var passed = new LocalBridge.Response {
                status = "OK",
                checks = new[] {new RuntimeChecks.Check {passed = true}, new RuntimeChecks.Check {passed = true}},
                measurements = new[] {new RuntimeMeasurements.Result {valid = true}, new RuntimeMeasurements.Result {valid = true}},
                cleanup = new CleanupReport {overall = "full"}
            };
            var pass = TutorGameplayVerification.Classify(planCase, passed);
            Assert.AreEqual("passed", pass.status);
            Assert.IsTrue(pass.passed && !pass.unexpectedFailure && !pass.expectedFailure && !pass.retryable && !pass.progressMutation);
            Assert.AreEqual(2, pass.checksPassed);
            Assert.AreEqual(2, pass.measurementsValid);

            var expectedCase = new TutorGameplayVerification.PlanCase {id = "case-b", pattern = "jump-arc", expectedFailure = true, boundedRetries = 1};
            var expected = TutorGameplayVerification.Classify(expectedCase, new LocalBridge.Response {
                status = "FAIL", checks = new[] {new RuntimeChecks.Check {passed = false}}, cleanup = new CleanupReport {overall = "full"}
            });
            Assert.AreEqual("expected-failure-observed", expected.status);
            Assert.IsTrue(expected.expectedFailure && !expected.unexpectedFailure && !expected.passed);

            var regression = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "FAIL", checks = new[] {new RuntimeChecks.Check {passed = false}}, cleanup = new CleanupReport {overall = "full"}
            });
            Assert.AreEqual("regression", regression.status);
            Assert.IsTrue(regression.unexpectedFailure && !regression.passed);

            var cleanupBad = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "OK", checks = new[] {new RuntimeChecks.Check {passed = true}}, cleanup = new CleanupReport {overall = "partial"}
            });
            Assert.AreEqual("cleanup-incomplete", cleanupBad.status);
            Assert.IsTrue(cleanupBad.unexpectedFailure && !cleanupBad.passed);

            var invalidMeasure = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "OK", checks = new[] {new RuntimeChecks.Check {passed = true}},
                measurements = new[] {new RuntimeMeasurements.Result {valid = false}}, cleanup = new CleanupReport {overall = "full"}
            });
            Assert.AreEqual("inconclusive", invalidMeasure.status);
            Assert.IsFalse(invalidMeasure.passed);

            var noResponse = TutorGameplayVerification.Classify(planCase, null);
            Assert.AreEqual("no-response", noResponse.status);
            Assert.IsTrue(noResponse.retryable);

            var blocked = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {status = "ERROR"});
            Assert.AreEqual("blocked", blocked.status);
            Assert.IsTrue(blocked.retryable);

            var cancelled = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {status = "CANCELLED"});
            Assert.AreEqual("cancelled", cancelled.status);

            var comparison = TutorGameplayVerification.CompareOutcome(pass, regression);
            Assert.IsTrue(comparison.compatible && comparison.regression && !comparison.improved && comparison.statusChanged);
            Assert.AreEqual(-2, comparison.checkDelta);
            var incompatible = TutorGameplayVerification.CompareOutcome(pass, expected);
            Assert.IsFalse(incompatible.compatible && incompatible.regression);
            Assert.IsTrue(incompatible.summary.Contains("cannot be compared"));

            TutorGameplayVerification.ResetHistory();
            for(int i = 0; i < 20; i++)
                TutorGameplayVerification.RecordOutcome(new TutorGameplayVerification.Outcome {caseId = "case-" + i, pattern = "walk-forward", status = "passed"});
            var recent = TutorGameplayVerification.RecentOutcomes();
            Assert.AreEqual(TutorGameplayVerification.MaxHistory, recent.Length);
            Assert.AreEqual("case-4", recent[0].caseId);
            Assert.AreEqual("case-19", recent[recent.Length - 1].caseId);
            TutorGameplayVerification.ResetHistory();
        }
    }
}
