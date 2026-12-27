using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy.Fixtures;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV141TeachingEvidenceRegression
    {
        private const string EmptyScriptPath = "Assets/TutorFixtureScripts/V141EmptyMovement.cs";
        private const string ValidScriptPath = "Assets/TutorFixtureScripts/V141ValidMovement.cs";

        private static string NewTempPath(string label) =>
            Path.Combine(Path.GetTempPath(), "tutor-v141-" + label + "-" + Guid.NewGuid().ToString("N") + ".json");

        private static void DeleteSuffixes(string path)
        {
            if(string.IsNullOrEmpty(path)) return;
            foreach(string suffix in new[] {"", ".previous", ".tmp", ".corrupt"})
                try { if(File.Exists(path + suffix)) File.Delete(path + suffix); } catch { }
        }

        private static string Unique(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        private static TutorLessonEvidence.ScriptInspection Inspect(string source, string typeName = "Movement")
        {
            return TutorLessonEvidence.InspectSource("Assets/Scripts/Movement.cs", source, typeName);
        }

        private static RuntimeChecks.Check RuntimeCheck(string target, string kind, string component, bool passed)
        {
            return new RuntimeChecks.Check {
                label = passed ? "Movement check" : "Movement check failed",
                detail = passed ? "Player moved" : "Player did not move",
                kind = kind, target = target, component = component, passed = passed
            };
        }

        [Test]
        public void SourceInspectionDistinguishesEmptyStubsFromExecutableMethodBodies()
        {
            var empty = Inspect(@"
using UnityEngine;
public class Movement : MonoBehaviour {
    void Start() { }
    void Update() {
        // controller.Move(direction);
        /* controller.Move(other); */
    }
}");
            Assert.IsTrue(empty.found && empty.balanced && empty.sourceAvailable);
            Assert.IsTrue(empty.stub);
            Assert.IsFalse(empty.verified);
            Assert.AreEqual("stub", empty.state);
            CollectionAssert.Contains(empty.methods, "Start");
            CollectionAssert.Contains(empty.methods, "Update");
            CollectionAssert.DoesNotContain(empty.implementedMethods, "Update");
            Assert.That(empty.summary, Does.Contain("Empty lifecycle methods compile but do not implement behavior"));

            var returnsOnly = Inspect("public class Movement : MonoBehaviour { void Update() { return; } }");
            Assert.IsTrue(returnsOnly.stub && !returnsOnly.verified, "A bare return is still a stub.");

            var notImplemented = Inspect("public class Movement : MonoBehaviour { void Update() { throw new NotImplementedException(); } }");
            Assert.IsTrue(notImplemented.stub && !notImplemented.verified, "NotImplementedException is still a stub.");

            var valid = Inspect(@"
public class Movement : MonoBehaviour {
    CharacterController controller;
    void Update() {
        Vector3 direction = new Vector3(1f, 0f, 0f);
        if(controller != null) controller.Move(direction * Time.deltaTime);
    }
}");
            Assert.IsTrue(valid.found && valid.balanced && valid.verified && !valid.stub);
            Assert.AreEqual("verified", valid.state);
            CollectionAssert.Contains(valid.implementedMethods, "Update");

            var expressionBody = Inspect("public class Movement : MonoBehaviour { void Update() => controller.Move(Vector3.forward); }");
            Assert.IsTrue(expressionBody.verified && !expressionBody.stub, "Expression-bodied movement is executable.");

            var expressionStub = Inspect("public class Movement : MonoBehaviour { void Update() => throw new NotImplementedException(); }");
            Assert.IsTrue(expressionStub.stub && !expressionStub.verified);

            var missing = Inspect("public class Other : MonoBehaviour { void Update() { Run(); } }", "Movement");
            Assert.IsFalse(missing.found || missing.verified);
            Assert.AreEqual("not-verified", missing.state);

            var unbalanced = Inspect("public class Movement : MonoBehaviour { void Update() { controller.Move( }");
            Assert.IsFalse(unbalanced.balanced || unbalanced.verified);

            var fixtureEmpty = TutorLessonEvidence.InspectScript(EmptyScriptPath, "V141EmptyMovement");
            Assert.IsTrue(fixtureEmpty.found && fixtureEmpty.stub && !fixtureEmpty.verified, fixtureEmpty.summary);
            var fixtureValid = TutorLessonEvidence.InspectScript(ValidScriptPath, "V141ValidMovement");
            Assert.IsTrue(fixtureValid.found && fixtureValid.verified && !fixtureValid.stub, fixtureValid.summary);
            Assert.IsFalse(TutorLessonEvidence.InspectScript("Assets/../outside.cs", "Movement").sourceAvailable);
        }

        [Test]
        public void EmptyAttachedMovementScriptAndConfirmedReviewDoNotCompleteGameplayLesson()
        {
            string oldDev = Lessons.ActiveDeveloper;
            string oldEvidence = TutorLessonEvidence.StorePathOverride;
            string store = NewTempPath("empty-evidence");
            string dev = Unique("v141-empty");
            string targetName = Unique("V141Player");
            GameObject go = null;
            string profilePath = null;
            TutorLessonEvidence.StorePathOverride = store;
            try
            {
                go = new GameObject(targetName);
                go.AddComponent<V141EmptyMovement>();
                Lessons.UseDeveloper(dev);
                profilePath = Lessons.ActiveDeveloperStorage;
                string packId = Unique("v141-empty-pack");
                var pack = new Lessons.Pack {
                    id = packId, title = "Empty movement script regression",
                    steps = new[] {
                        new Lessons.Step {text = "Create the player object.", kind = "exists", target = targetName},
                        new Lessons.Step {text = "Create the movement script in the code editor.", kind = "scriptAsset", target = EmptyScriptPath, value = "V141EmptyMovement"},
                        new Lessons.Step {text = "Attach the script to the player.", kind = "script", target = targetName, component = "V141EmptyMovement", value = EmptyScriptPath, hint = "PRIVATE_V141_HINT"},
                        new Lessons.Step {
                            text = "Review your player movement setup. In Play Mode test that WASD moves the player and ask your tutor to run a runtime movement check. Why: Runtime behavior and an explanation show the setup works.",
                            kind = "reviewCheckpoint", target = targetName
                        }
                    }
                };
                Lessons.SetTemporary(pack);
                Assert.IsTrue(Lessons.EvaluateWithPrerequisites(pack, 2).passed, "Setup and attachment checks pass for the empty compiled script.");
                var progress = Lessons.ProgressFor(pack);
                progress.index = 3; progress.hint = false; Lessons.SaveProgress();
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 3));
                Assert.IsTrue(Lessons.ConfirmationPending);
                Assert.IsTrue(Lessons.ConfirmPendingReview(), "The review confirmation advances past the learner attestation step.");
                Assert.AreEqual(4, Lessons.ProgressFor(pack).index, "All authored steps are finished.");

                var assess = TutorTeaching.Assess(packId, 3);
                Assert.IsTrue(assess.stepsComplete, "Authored steps are complete, but that is not the same as verified evidence.");
                Assert.IsFalse(assess.complete, "An empty attached movement script plus review confirmation must not complete gameplay evidence.");
                Assert.IsFalse(assess.verified);
                Assert.IsTrue(assess.evidencePending);
                Assert.AreEqual("evidence-pending", assess.status);
                Assert.AreEqual("needs-work", assess.implementation);
                Assert.AreEqual("review-confirmed", assess.knowledge, "Legacy knowledge field keeps the learner attestation label.");
                Assert.IsTrue(assess.implementationRequired && !assess.implementationVerified);
                Assert.AreEqual("stub", assess.implementationEvidence, "Static inspection must detect empty Start/Update as a stub.");
                Assert.IsTrue(assess.runtimeRequired && !assess.runtimeVerified);
                Assert.AreEqual("not-verified", assess.runtimeEvidence);
                Assert.IsTrue(assess.knowledgeRequired && assess.knowledgeAttested);
                Assert.AreEqual("attestation-only", assess.knowledgeEvidence);
                CollectionAssert.Contains(assess.missingEvidence, "implementation");
                CollectionAssert.Contains(assess.missingEvidence, "runtime");
                Assert.That(assess.evidenceBoundary, Does.Contain("review confirmation is never gameplay proof"));
                Assert.That(assess.evidenceSummary, Does.Contain("stub"));
                Assert.That(string.Join(" ", assess.items), Does.Contain("review confirmation is never gameplay proof"));
                Assert.IsNotNull(assess.evidence);
                Assert.IsNotNull(assess.evidence.scripts);
                Assert.AreEqual("stub", assess.evidence.scripts.Single().state);
                Assert.AreEqual(4, Lessons.ProgressFor(pack).index, "Assessment must remain read-only.");

                var view = TutorLearningPanel.Capture();
                Assert.IsFalse(view.complete, "Learning view must not show a completed gameplay lesson.");
                Assert.IsTrue(view.stepsComplete && view.evidencePending);
                Assert.AreEqual("evidence-pending", view.status);
                Assert.AreEqual("implementation-evidence-required", view.classification);
                Assert.AreEqual("stub", view.implementationEvidence);
                Assert.AreEqual("not-verified", view.runtimeEvidence);
                Assert.AreEqual("attestation-only", view.knowledgeEvidence);
                Assert.AreNotEqual("Lesson complete.", view.feedback);
                Assert.That(view.feedback, Does.Contain("stub"));
                Assert.That(view.boundary, Does.Contain("review confirmation"));
                Assert.AreEqual("Stub or empty implementation (needs work)", TutorLearningPanel.EvidenceLabel(view.implementationEvidence));
                Assert.That(TutorLearningPanel.EvidenceLabel("review-confirmed"), Does.Contain("attestation only"));
                Assert.That(TutorLearningPanel.EvidenceLabel("attestation-only"), Does.Contain("not gameplay proof"));
                Assert.That(TutorLearningPanel.EvidenceLabel("not-required"), Does.Contain("manual/setup"));
                string viewJson = JsonUtility.ToJson(view);
                Assert.IsFalse(viewJson.Contains("PRIVATE_V141_HINT"), "Evidence reporting must never leak hidden hint text.");
                Assert.IsFalse(viewJson.Contains("Lesson complete."));

                var plan = TutorAdaptiveTeaching.Create(packId, 3, "teaching", 2);
                Assert.AreEqual("implementation-evidence-required", plan.classification);
                Assert.IsFalse(plan.complete, "The lesson is not complete while required evidence is pending.");
                Assert.IsFalse(plan.automaticProgressMutation || plan.automaticAdvance);
                Assert.IsNotNull(plan.lessonEvidence);
                Assert.IsTrue(plan.lessonEvidence.pending && !plan.lessonEvidence.verified);
                Assert.That(plan.oneNextStep, Does.Contain("implementation"));
                Assert.That(plan.assessmentBoundary, Does.Contain("implementation evidence"));
                Assert.That(plan.assessmentBoundary, Does.Contain("review"));
                Assert.IsFalse(JsonUtility.ToJson(plan).Contains("PRIVATE_V141_HINT"));
                Assert.AreEqual(4, Lessons.ProgressFor(pack).index, "Planning must not change progress.");

                var audit = TutorTeaching.Audit(pack);
                Assert.IsTrue(audit.portable, "The lesson is still portable; diagnostics are advisory.");
                Assert.IsTrue(audit.advisoryCount > 0);
                Assert.IsFalse(audit.implementationGuidancePresent);
                Assert.IsTrue(audit.advisories.Any(a => a.code == "implementation-guidance-missing"));
                Assert.That(string.Join(" ", audit.items), Does.Contain("authoringAdvisory=true;blocking=false"));
                Assert.IsFalse(JsonUtility.ToJson(audit).Contains("PRIVATE_V141_HINT"));
            }
            finally
            {
                try { if(Lessons.ConfirmationPending || Lessons.CloseConfirmationPending) Lessons.CancelPendingUi(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                TutorLessonEvidence.StorePathOverride = oldEvidence;
                DeleteSuffixes(store);
                DeleteSuffixes(profilePath);
                if(go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ValidImplementationNeedsSeparateRuntimeEvidenceBeforeGameplayLessonCompletes()
        {
            string oldDev = Lessons.ActiveDeveloper;
            string oldEvidence = TutorLessonEvidence.StorePathOverride;
            string store = NewTempPath("valid-evidence");
            string dev = Unique("v141-valid");
            string targetName = Unique("V141Player");
            GameObject go = null;
            string profilePath = null;
            TutorLessonEvidence.StorePathOverride = store;
            try
            {
                go = new GameObject(targetName);
                go.AddComponent<CharacterController>();
                go.AddComponent<V141ValidMovement>();
                Lessons.UseDeveloper(dev);
                profilePath = Lessons.ActiveDeveloperStorage;
                string packId = Unique("v141-valid-pack");
                var pack = new Lessons.Pack {
                    id = packId, title = "Valid movement evidence regression",
                    steps = new[] {
                        new Lessons.Step {text = "Create the player object.", kind = "exists", target = targetName},
                        new Lessons.Step {text = "Create the movement script in the code editor.", kind = "scriptAsset", target = ValidScriptPath, value = "V141ValidMovement"},
                        new Lessons.Step {text = "Attach the script to the player.", kind = "script", target = targetName, component = "V141ValidMovement", value = ValidScriptPath},
                        new Lessons.Step {
                            text = "Review your player movement setup. In Play Mode test that WASD moves the player and ask your tutor to run a runtime movement check. Why: Runtime behavior matters.",
                            kind = "reviewCheckpoint", target = targetName
                        }
                    }
                };
                Lessons.SetTemporary(pack);
                Assert.IsTrue(Lessons.EvaluateWithPrerequisites(pack, 2).passed, "Valid script setup evaluates.");
                var progress = Lessons.ProgressFor(pack);
                progress.index = 3; progress.hint = false; Lessons.SaveProgress();
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 3));
                Assert.IsTrue(Lessons.ConfirmPendingReview());
                Assert.AreEqual(4, Lessons.ProgressFor(pack).index);

                var beforeRuntime = TutorTeaching.Assess(packId, 3);
                Assert.IsTrue(beforeRuntime.stepsComplete && !beforeRuntime.complete && beforeRuntime.evidencePending);
                Assert.IsTrue(beforeRuntime.implementationRequired && beforeRuntime.implementationVerified);
                Assert.AreEqual("verified", beforeRuntime.implementationEvidence);
                Assert.IsTrue(beforeRuntime.runtimeRequired && !beforeRuntime.runtimeVerified);
                Assert.AreEqual("not-verified", beforeRuntime.runtimeEvidence);
                CollectionAssert.AreEqual(new[] {"runtime"}, beforeRuntime.missingEvidence);
                Assert.AreEqual("runtime-evidence-required", TutorAdaptiveTeaching.Create(packId, 3).classification);
                Assert.AreEqual("evidence-pending", TutorLearningPanel.Capture().status);

                TutorLessonEvidence.RecordRuntime(packId, "runtime.assert", "OK", new[] {RuntimeCheck("SomeUnrelatedObject", "movement", "CharacterController", true)});
                var unrelated = TutorTeaching.Assess(packId, 3);
                Assert.IsFalse(unrelated.runtimeVerified, "An unrelated runtime check must not verify this lesson.");
                Assert.IsTrue(unrelated.evidencePending && !unrelated.complete);

                TutorLessonEvidence.RecordRuntime(packId, "runtime.assert", "FAIL", new[] {RuntimeCheck(targetName, "movement", "CharacterController", false)});
                var failed = TutorTeaching.Assess(packId, 3);
                Assert.IsFalse(failed.runtimeVerified || failed.complete);
                Assert.AreEqual("needs-work", failed.runtimeEvidence, "A failed runtime check is not silently ignored.");
                CollectionAssert.Contains(failed.missingEvidence, "runtime");

                var runtimeReport = TutorLessonEvidence.GetRuntimeReport(packId);
                Assert.IsTrue(runtimeReport.readOnly && !runtimeReport.progressMutation);
                Assert.IsTrue(runtimeReport.hasRecord && runtimeReport.status == "FAIL" && !runtimeReport.verified);

                TutorLessonEvidence.RecordRuntime(packId, "runtime.assert", "OK", new[] {RuntimeCheck(targetName, "movement", "CharacterController", true)});
                var verified = TutorTeaching.Assess(packId, 3);
                Assert.IsTrue(verified.stepsComplete && verified.complete && verified.verified && !verified.evidencePending);
                Assert.AreEqual("complete", verified.status);
                Assert.AreEqual("verified", verified.implementation);
                Assert.AreEqual("verified", verified.implementationEvidence);
                Assert.AreEqual("verified", verified.runtimeEvidence);
                Assert.IsTrue(verified.runtimeVerified && verified.implementationVerified);
                Assert.AreEqual("attestation-only", verified.knowledgeEvidence, "Review confirmation remains a learner attestation, not mastery.");
                Assert.AreEqual("review-confirmed", verified.knowledge);
                Assert.IsTrue(verified.knowledgeAttested);
                Assert.AreEqual(0, verified.missingEvidence.Length);
                Assert.That(verified.evidenceBoundary, Does.Contain("review confirmation is never gameplay proof"));
                Assert.AreEqual(4, Lessons.ProgressFor(pack).index, "Runtime evidence recording must not mutate lesson progress.");

                var view = TutorLearningPanel.Capture();
                Assert.IsTrue(view.complete && !view.evidencePending);
                Assert.AreEqual("complete", view.status);
                Assert.AreEqual("complete", view.classification);
                Assert.AreEqual("Lesson complete.", view.feedback);
                Assert.AreEqual("verified", view.implementationEvidence);
                Assert.AreEqual("verified", view.runtimeEvidence);
                Assert.AreEqual("attestation-only", view.knowledgeEvidence);
                Assert.That(view.boundary, Does.Contain("learner-confirmed"));
                Assert.IsTrue(JsonUtility.ToJson(view).Contains("review-confirmed") || JsonUtility.ToJson(view).Contains("attestation"));

                var plan = TutorAdaptiveTeaching.Create(packId, 3, "teaching", 2);
                Assert.AreEqual("complete-awaiting-independent-review", plan.classification);
                Assert.IsTrue(plan.complete);
                Assert.IsNotNull(plan.lessonEvidence);
                Assert.IsTrue(plan.lessonEvidence.verified && !plan.lessonEvidence.pending);
                Assert.That(plan.assessmentBoundary, Does.Contain("implementation evidence"));
                Assert.That(plan.assessmentBoundary, Does.Contain("do not by themselves prove understanding or a learning deficiency"));
                Assert.IsFalse(JsonUtility.ToJson(plan).Contains("PRIVATE_V141_HINT"));

                Assert.IsTrue(File.Exists(store));
                string stored = File.ReadAllText(store);
                Assert.That(stored, Does.Contain(packId));
                Assert.IsFalse(stored.Contains("WASD"), "Runtime evidence stores bounded check summaries, not lesson review or hint text.");
                Assert.IsFalse(stored.Contains("PRIVATE_V141_HINT"));
            }
            finally
            {
                try { if(Lessons.ConfirmationPending || Lessons.CloseConfirmationPending) Lessons.CancelPendingUi(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                TutorLessonEvidence.StorePathOverride = oldEvidence;
                DeleteSuffixes(store);
                DeleteSuffixes(profilePath);
                if(go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ManualNonGameplayLessonsCompleteWithoutRuntimeOrScriptRequirements()
        {
            string oldDev = Lessons.ActiveDeveloper;
            string oldEvidence = TutorLessonEvidence.StorePathOverride;
            string store = NewTempPath("manual-evidence");
            string dev = Unique("v141-manual");
            string targetName = Unique("V141Manual");
            GameObject go = null;
            string profilePath = null;
            TutorLessonEvidence.StorePathOverride = store;
            try
            {
                go = new GameObject(targetName);
                Lessons.UseDeveloper(dev);
                profilePath = Lessons.ActiveDeveloperStorage;
                string packId = Unique("v141-manual-pack");
                var pack = new Lessons.Pack {
                    id = packId, title = "Manual non-gameplay lesson regression",
                    steps = new[] {
                        new Lessons.Step {text = "Create the origin marker.", kind = "exists", target = targetName},
                        new Lessons.Step {text = "Place the marker at the world origin.", kind = "position", target = targetName, position = Vector3.zero, tolerance = 0.01f, hint = "PRIVATE_V141_MANUAL_HINT"},
                        new Lessons.Step {
                            text = "Explain in your own words why the marker is placed at the origin, then review your setup with your tutor. Why: Explaining the placement confirms the intent.",
                            kind = "reviewCheckpoint", target = targetName
                        }
                    }
                };
                Lessons.SetTemporary(pack);
                Assert.IsTrue(Lessons.EvaluateWithPrerequisites(pack, 1).passed);
                var progress = Lessons.ProgressFor(pack);
                progress.index = 2; progress.hint = false; Lessons.SaveProgress();
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 2));
                Assert.IsTrue(Lessons.ConfirmPendingReview());
                Assert.AreEqual(3, Lessons.ProgressFor(pack).index);

                var assess = TutorTeaching.Assess(packId, 2);
                Assert.IsTrue(assess.stepsComplete && assess.complete && assess.verified, assess.evidenceSummary);
                Assert.IsFalse(assess.evidencePending);
                Assert.AreEqual("complete", assess.status);
                Assert.IsFalse(assess.implementationRequired, "A manual lesson without scripts does not require implementation inspection.");
                Assert.IsTrue(assess.implementationVerified);
                Assert.AreEqual("not-required", assess.implementationEvidence);
                Assert.IsFalse(assess.runtimeRequired, "A manual non-gameplay lesson does not require runtime evidence.");
                Assert.IsTrue(assess.runtimeVerified);
                Assert.AreEqual("not-required", assess.runtimeEvidence);
                Assert.IsTrue(assess.knowledgeRequired && assess.knowledgeAttested);
                Assert.AreEqual("attestation-only", assess.knowledgeEvidence);
                Assert.AreEqual("review-confirmed", assess.knowledge);
                Assert.AreEqual(0, assess.missingEvidence.Length);
                Assert.That(assess.evidenceBoundary, Does.Contain("review confirmation is never gameplay proof"));
                Assert.IsTrue(string.IsNullOrEmpty(TutorLessonEvidence.GetRuntimeReport(packId).status) || !TutorLessonEvidence.GetRuntimeReport(packId).hasRecord);

                var view = TutorLearningPanel.Capture();
                Assert.IsTrue(view.complete && view.stepsComplete && !view.evidencePending);
                Assert.AreEqual("complete", view.status);
                Assert.AreEqual("not-required", view.implementationEvidence);
                Assert.AreEqual("not-required", view.runtimeEvidence);
                Assert.AreEqual("attestation-only", view.knowledgeEvidence);
                Assert.AreEqual("Not required for this manual/setup lesson", TutorLearningPanel.EvidenceLabel(view.implementationEvidence));
                var plan = TutorAdaptiveTeaching.Create(packId, 2);
                Assert.AreEqual("complete-awaiting-independent-review", plan.classification);
                Assert.IsTrue(plan.complete);
                Assert.IsFalse(JsonUtility.ToJson(view).Contains("PRIVATE_V141_MANUAL_HINT"));

                var audit = TutorTeaching.Audit(pack);
                Assert.IsTrue(audit.portable && audit.hintsRedacted);
                Assert.AreEqual(0, audit.advisoryCount, "Non-gameplay manual lessons need no gaming-evidence advisories.");

                // A review-free setup lesson also completes without runtime or implementation requirements.
                string simpleId = Unique("v141-simple");
                var simple = new Lessons.Pack {
                    id = simpleId, title = "Simple setup lesson",
                    steps = new[] {new Lessons.Step {text = "Create the marker.", kind = "exists", target = targetName}}
                };
                Lessons.SetTemporary(simple);
                var simpleProgress = Lessons.ProgressFor(simple);
                Assert.AreEqual(0, simpleProgress.index);
                var ready = TutorTeaching.Assess(simpleId, 0);
                Assert.IsFalse(ready.complete);
                Assert.AreEqual("ready-to-advance", ready.status);
                Assert.IsFalse(ready.implementationRequired || ready.runtimeRequired || ready.knowledgeRequired);
                simpleProgress.index = 1; Lessons.SaveProgress();
                var done = TutorTeaching.Assess(simpleId, 0);
                Assert.IsTrue(done.complete && done.verified, done.evidenceSummary);
                Assert.AreEqual("complete", done.status);
                Assert.AreEqual("not-assessed", done.knowledgeEvidence);
                Assert.AreEqual(0, done.missingEvidence.Length);
            }
            finally
            {
                try { if(Lessons.ConfirmationPending || Lessons.CloseConfirmationPending) Lessons.CancelPendingUi(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                TutorLessonEvidence.StorePathOverride = oldEvidence;
                DeleteSuffixes(store);
                DeleteSuffixes(profilePath);
                if(go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AuthoringAuditAdvisoriesPreservePortableFlexibleFormatsAndTeachImplementation()
        {
            string packId = Unique("v141-audit");
            string badHint = "PRIVATE_V141_AUDIT_HINT";
            var weak = new Lessons.Pack {
                id = packId, title = "Weak script lesson",
                steps = new[] {
                    new Lessons.Step {text = "Create Movement.cs.", kind = "scriptAsset", target = EmptyScriptPath, value = "V141EmptyMovement", hint = badHint},
                    new Lessons.Step {text = "Attach Movement.cs to Player.", kind = "script", target = "Player", component = "V141EmptyMovement", value = EmptyScriptPath},
                    new Lessons.Step {text = "Review the setup with your tutor.", kind = "reviewCheckpoint", target = "Player"}
                }
            };
            var audit = TutorTeaching.Audit(weak);
            Assert.IsTrue(audit.portable, "Authoring diagnostics must stay advisory, not break portability.");
            Assert.AreEqual(0, audit.issues.Length);
            Assert.IsTrue(audit.advisoryCount >= 2);
            Assert.IsFalse(audit.implementationGuidancePresent);
            Assert.IsFalse(audit.runtimeVerificationMentioned);
            CollectionAssert.Contains(audit.advisories.Select(a => a.code).ToArray(), "implementation-guidance-missing");
            CollectionAssert.Contains(audit.advisories.Select(a => a.code).ToArray(), "runtime-verification-missing");
            Assert.That(string.Join(" ", audit.items), Does.Contain("Empty lifecycle methods compile"));
            Assert.That(string.Join(" ", audit.items), Does.Contain("Review confirmation is an attestation"));
            Assert.IsFalse(JsonUtility.ToJson(audit).Contains(badHint), "Advisories must inspect authored text, never hidden hints.");
            Assert.IsTrue(audit.hintsRedacted);

            // Custom authored text format stays valid: no forced template/schema.
            var flexible = new Lessons.Pack {
                id = Unique("v141-flex"), title = "Custom format",
                steps = new[] {
                    new Lessons.Step {
                        text = "Custom narrative without bullets. Write the Update logic to read the Move input, calculate velocity and call CharacterController.Move. Later in Play Mode verify that pressing W moves the player.",
                        kind = "scriptAsset", target = EmptyScriptPath, value = "V141EmptyMovement"
                    },
                    new Lessons.Step {text = "Review what you observed and explain the movement math.", kind = "reviewCheckpoint"}
                }
            };
            Assert.DoesNotThrow(() => Lessons.Validate(new[] {flexible}));
            var flexibleAudit = TutorTeaching.Audit(flexible);
            Assert.IsTrue(flexibleAudit.portable);
            Assert.IsTrue(flexibleAudit.implementationGuidancePresent);
            Assert.IsTrue(flexibleAudit.runtimeVerificationMentioned);
            Assert.IsFalse(flexibleAudit.advisories.Any(a => a.code == "implementation-guidance-missing"));
            Assert.IsFalse(flexibleAudit.advisories.Any(a => a.code == "runtime-verification-missing"));

            var representative = TutorLessonGuide.PlayerMovement(
                id: "v141-player-movement", title: "Build controllable player movement",
                ground: "Floor", player: "Player", scriptPath: EmptyScriptPath, scriptClass: "V141EmptyMovement",
                inputActions: "Assets/InputSystem_Actions.inputactions", includeJump: false);
            Assert.DoesNotThrow(() => Lessons.Validate(new[] {representative}));
            var guideAudit = TutorTeaching.Audit(representative);
            Assert.IsTrue(guideAudit.portable, "Representative movement lesson must remain portable.");
            Assert.IsTrue(guideAudit.implementationGuidancePresent, "Player movement lesson explicitly teaches implementation.");
            Assert.IsTrue(guideAudit.runtimeVerificationMentioned, "Player movement lesson calls for Play Mode runtime verification.");
            Assert.IsFalse(guideAudit.advisories.Any(a => a.code == "implementation-guidance-missing"));
            Assert.IsFalse(guideAudit.advisories.Any(a => a.code == "runtime-verification-missing"));
            Assert.IsFalse(guideAudit.advisories.Any(a => a.code == "explanation-checkpoint-missing"));
            var scriptStepIndex = Array.FindIndex(representative.steps, s => s.kind == "scriptAsset");
            Assert.GreaterOrEqual(scriptStepIndex, 0);
            var guide = TutorLessonGuide.For(representative, scriptStepIndex, representative.steps[scriptStepIndex]);
            string howTo = string.Join(" ", guide.howTo);
            Assert.That(howTo, Does.Contain("Implement the behavior inside the class"));
            Assert.That(howTo, Does.Contain("empty lifecycle methods compile but do nothing"));
            var review = representative.steps.Last();
            Assert.AreEqual("reviewCheckpoint", review.kind, "Review remains the final learner confirmation step.");
            Assert.That(review.text, Does.Contain("not gameplay proof"));
            Assert.That(review.text, Does.Contain("Play Mode"));
            Assert.That(review.text, Does.Contain("runtime movement check"));
        }

        [Test]
        public void RuntimeEvidenceStoreIsPersistentReadOnlyBoundedAndPerProfile()
        {
            string oldDev = Lessons.ActiveDeveloper;
            string oldEvidence = TutorLessonEvidence.StorePathOverride;
            string store = NewTempPath("store-evidence");
            string lesson = Unique("v141-store");
            TutorLessonEvidence.StorePathOverride = null;
            try
            {
                string devA = Unique("v141-profile-a");
                string devB = Unique("v141-profile-b");
                Lessons.UseDeveloper(devA);
                string storageA = Lessons.ActiveDeveloperStorage;
                string pathA = TutorLessonEvidence.StorePath;
                Lessons.UseDeveloper(devB);
                string storageB = Lessons.ActiveDeveloperStorage;
                string pathB = TutorLessonEvidence.StorePath;
                Assert.AreNotEqual(pathA, pathB, "Runtime records are isolated per developer profile by default.");
                Assert.That(pathA, Does.Contain("TutorRuntimeEvidence-"));
                TutorLessonEvidence.StorePathOverride = store;
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteSuffixes(storageA);
                DeleteSuffixes(storageB);

                TutorLessonEvidence.RecordRuntime(lesson, "runtime.assert", "OK", new[] {
                    new RuntimeChecks.Check {label = "Check " + lesson, kind = "movement", target = "Player", component = "CharacterController", passed = true}
                });
                Assert.IsTrue(File.Exists(store));
                var report = TutorLessonEvidence.CaptureRuntime(lesson);
                Assert.IsTrue(report.hasRecord && report.verified && report.status == "OK");
                Assert.AreEqual(1, report.checksPassed);
                Assert.AreEqual(1, report.checksTotal);
                Assert.IsTrue(report.readOnly && !report.progressMutation);
                Assert.IsTrue(string.Join(" ", report.limitations).Contains("not proof"));

                // A failing status overrides all-passing flags.
                var failed = TutorLessonEvidence.RecordRuntime(lesson, "verify.run", "FAIL", new[] {
                    new RuntimeChecks.Check {label = "Failure", kind = "movement", target = "Player", component = "CharacterController", passed = true}
                });
                Assert.IsFalse(failed.passed, "Only status OK with all checks passing is verified.");
                Assert.IsFalse(TutorLessonEvidence.CaptureRuntime(lesson).verified);
                Assert.AreEqual("FAIL", TutorLessonEvidence.CaptureRuntime(lesson).status);

                Assert.Throws<ArgumentException>(() => TutorLessonEvidence.RecordRuntime("../escape", "runtime.assert", "OK", new[] {new RuntimeChecks.Check {passed = true}}));
                Assert.Throws<ArgumentException>(() => TutorLessonEvidence.RecordRuntime(lesson, "runtime.assert", "OK", Array.Empty<RuntimeChecks.Check>()));
                Assert.Throws<ArgumentException>(() => TutorLessonEvidence.RecordRuntime("bad\nlesson", "runtime.assert", "OK", new[] {new RuntimeChecks.Check {passed = true}}));

                File.WriteAllText(store, "not valid json");
                foreach(var suffix in new[] {".previous", ".tmp"}) { if(File.Exists(store + suffix)) File.Delete(store + suffix); }
                var unavailable = TutorLessonEvidence.CaptureRuntime(lesson);
                Assert.AreEqual("unavailable", unavailable.status, "A corrupt runtime store degrades to unverified instead of throwing.");
                Assert.IsFalse(unavailable.verified || unavailable.hasRecord);
                Assert.That(unavailable.summary, Does.Contain("remains unverified"));

                var safe = TutorLessonEvidence.CaptureRuntime("../escape");
                Assert.IsFalse(safe.hasRecord || safe.verified);
                Assert.That(string.Join(" ", safe.items), Does.Contain("progressMutation=false"));
            }
            finally
            {
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                TutorLessonEvidence.StorePathOverride = oldEvidence;
                DeleteSuffixes(store);
            }
        }

        [Test]
        public void ReloadAndTransientCaptureFailuresDoNotStallScriptStepAutoAdvance()
        {
            string oldDev = Lessons.ActiveDeveloper;
            string dev = Unique("v141-flow");
            string targetName = Unique("V141FlowPlayer");
            string packId = Unique("v141-flow-pack");
            GameObject go = null;
            string profilePath = null;
            try
            {
                go = new GameObject(targetName);
                go.AddComponent<CharacterController>();
                go.AddComponent<V141ValidMovement>();
                Lessons.UseDeveloper(dev);
                profilePath = Lessons.ActiveDeveloperStorage;
                var pack = new Lessons.Pack {
                    id = packId, title = "Script step auto-advance regression",
                    steps = new[] {new Lessons.Step {
                        text = "Attach and implement V141ValidMovement.",
                        kind = "script", target = targetName, component = "V141ValidMovement", value = ValidScriptPath
                    }}
                };

                // Simulate a domain reload resetting TutorLessonFlow statics while
                // the learner still has the Lesson view open on a verified script step.
                TutorLessonFlow.TestReset();
                Assert.IsFalse(TutorLessonFlow.ViewActive);
                Lessons.SetTemporary(pack);
                Assert.AreEqual("inactive", TutorLessonFlow.Current().state,
                    "Context reloads without an active view must not look like live pacing.");
                Assert.IsTrue(Lessons.EvaluateWithPrerequisites(pack, 0).passed, "Fixture script step is satisfied.");
                Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var obs));
                TutorLessonFlow.TestFrame(obs, 900d);
                Assert.IsTrue(TutorLessonFlow.ViewActive);
                Assert.AreEqual("pending", TutorLessonFlow.Current().state);
                TutorLessonFlow.TestTickAt(900.95d);
                Assert.AreEqual(1, Lessons.ProgressFor(pack).index,
                    "A verified script step still advances after post-reload pacing is re-armed.");

                // A transiently unavailable lesson must clear pending work but
                // keep the lesson view armed and retry when the lesson returns.
                Lessons.ClearTemporary();
                TutorLessonFlow.TestTickAt(901.3d);
                Assert.IsTrue(TutorLessonFlow.ViewActive,
                    "A transient capture failure must not permanently deactivate pacing.");
                Lessons.SetTemporary(pack);
                var restored = Lessons.FindPack(packId);
                Lessons.ProgressFor(restored).index = 0;
                Lessons.SaveProgress();
                TutorLessonFlow.TestTickAt(902.5d);
                Assert.AreEqual("pending", TutorLessonFlow.Current().state,
                    "Pacing resumes when the lesson context becomes available again.");
                TutorLessonFlow.TestTickAt(903.5d);
                Assert.AreEqual(1, Lessons.ProgressFor(restored).index,
                    "A fresh DONE pulse completes after recovery without getting stuck idle.");
            }
            finally
            {
                try { TutorLessonFlow.TestReset(); } catch { }
                try { if(Lessons.ConfirmationPending || Lessons.CloseConfirmationPending) Lessons.CancelPendingUi(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteSuffixes(profilePath);
                if(go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
