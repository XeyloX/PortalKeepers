using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    // Focused practical checks for gameplay verification guidance and
    // project-aware prerequisites. These are offline/source-level plans and
    // evaluator fixtures; they do not claim live Play Mode acceptance.
    public sealed class TutorV1371GameplayTeachingRegression
    {
        private static string Unique(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        private static TutorGameplayVerification.PrerequisiteCheck Prereq(TutorGameplayVerification.PlanCase planCase, string id) =>
            planCase.prerequisites.FirstOrDefault(p => p.id == id);

        [Test]
        public void GameplayPlansExposeProjectPrerequisitesAmbiguityAndCameraDependency()
        {
            string name = Unique("TutorGpTarget");
            var target = new GameObject(name);
            GameObject duplicate = null;
            GameObject cameraObject = null;
            try
            {
                // A bare object is not a playable actor or grounded body yet.
                var bare = TutorGameplayVerification.CreatePlan("jump", "jump-arc", name).cases[0];
                Assert.IsTrue(Prereq(bare, "target").satisfied);
                Assert.IsFalse(Prereq(bare, "actor-motion").satisfied);
                Assert.IsFalse(Prereq(bare, "grounding").satisfied);
                Assert.IsFalse(Prereq(bare, "player-input").satisfied);
                Assert.IsTrue(Prereq(bare, "playmode").environmentOnly, "Edit mode is an environment gap, not a learner defect.");
                Assert.IsTrue(bare.prerequisites.Any(p => p.id == "cleanup-contract" && p.environmentOnly));

                target.AddComponent<CharacterController>();
                var playablePlan = TutorGameplayVerification.CreatePlan("jump", "jump-arc", name);
                var playable = playablePlan.cases[0];
                Assert.IsTrue(Prereq(playable, "actor-motion").satisfied);
                Assert.IsTrue(Prereq(playable, "grounding").satisfied,
                    "Grounded observations require CharacterController; a Rigidbody-only target cannot silently satisfy it.");
                Assert.IsTrue(playablePlan.warnings.Any(w => w.Contains("player-input")),
                    "Planning should surface the missing PlayerInput project requirement before execution fails.");

                // Mouse-look/camera-relative plans depend on the real active camera.
                if(Camera.main == null)
                {
                    cameraObject = new GameObject(Unique("TutorGpMainCamera"));
                    cameraObject.tag = "MainCamera";
                    cameraObject.AddComponent<Camera>();
                }
                var relative = TutorGameplayVerification.CreatePlan("camera", "camera-relative", name).cases[0];
                Assert.IsTrue(Prereq(relative, "actor-motion").satisfied, "Camera-relative movement needs a movable body.");
                Assert.IsTrue(Prereq(relative, "camera-reference").satisfied,
                    "An active MainCamera-tagged camera satisfies the camera-relative prerequisite.");
                Assert.That(Prereq(relative, "camera-reference").detail, Does.Contain("MainCamera"));

                // Ambiguous names must be reported, not guessed or silently rewritten.
                duplicate = new GameObject(name);
                var ambiguousPlan = TutorGameplayVerification.CreatePlan("locomotion", "walk-forward", name);
                var ambiguous = ambiguousPlan.cases[0];
                Assert.IsFalse(Prereq(ambiguous, "target").satisfied);
                Assert.That(Prereq(ambiguous, "target").detail, Does.Contain("More than one match"));
                Assert.IsTrue(ambiguousPlan.warnings.Any(w => w.Contains("target")));
                var failed = RuntimeChecks.Evaluate(ambiguous.assertions[0], new RuntimeChecks.Context());
                Assert.IsFalse(failed.passed);
                Assert.That(failed.detail, Does.Contain("More than one match"));
            }
            finally
            {
                if(cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
                if(duplicate != null) UnityEngine.Object.DestroyImmediate(duplicate);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void GameplayClassificationSeparatesInfrastructureCancellationCleanupAndRegression()
        {
            string name = Unique("TutorGpClassify");
            var target = new GameObject(name);
            try
            {
                var planCase = TutorGameplayVerification.CreatePlan("locomotion", "walk-forward", name, 0, 1).cases[0];
                var error = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                    status = "ERROR", cleanup = new CleanupReport {overall = "full"}
                });
                Assert.AreEqual("blocked", error.status);
                Assert.IsTrue(error.retryable);
                Assert.IsFalse(error.unexpectedFailure, "Infrastructure failure must not be labelled a learner regression.");

                var cancelled = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                    status = "CANCELLED", cleanup = new CleanupReport {overall = "full"}
                });
                Assert.AreEqual("cancelled", cancelled.status);
                Assert.IsFalse(cancelled.passed || cancelled.unexpectedFailure || cancelled.retryable);

                var regression = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                    status = "FAIL",
                    checks = new[] {new RuntimeChecks.Check {passed = true, label = "moved"}, new RuntimeChecks.Check {passed = false, label = "direction"}},
                    cleanup = new CleanupReport {overall = "full"}
                });
                Assert.AreEqual("regression", regression.status);
                Assert.IsTrue(regression.unexpectedFailure && !regression.passed);

                var badCleanup = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                    status = "OK", checks = new[] {new RuntimeChecks.Check {passed = true, label = "moved"}},
                    cleanup = new CleanupReport {overall = "partial"}
                });
                Assert.AreEqual("cleanup-incomplete", badCleanup.status);
                Assert.IsTrue(badCleanup.unexpectedFailure && !badCleanup.passed);
                Assert.That(badCleanup.limitations.Any(l => l.Contains("Cleanup must be full")));

                var noEvidence = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                    status = "OK", checks = Array.Empty<RuntimeChecks.Check>(),
                    measurements = Array.Empty<RuntimeMeasurements.Result>(), cleanup = new CleanupReport {overall = "full"}
                });
                Assert.AreNotEqual("passed", noEvidence.status);
                Assert.IsFalse(noEvidence.passed);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void GameplayEvaluatorsVerifyActualMouseLookJumpLandingAndCameraRelativeEffects()
        {
            string name = Unique("TutorGpActor");
            string cameraName = Unique("TutorGpCamera");
            var target = new GameObject(name);
            var camera = new GameObject(cameraName);
            try
            {
                // Mouse look: measured rotation from a baseline, not presence of a component.
                var orbit = TutorGameplayVerification.CreatePlan("camera", "camera-orbit", name).cases[0].assertions[0];
                var lookContext = new RuntimeChecks.Context {SequenceRotation = _ => Quaternion.identity};
                target.transform.rotation = Quaternion.identity;
                var still = RuntimeChecks.Evaluate(orbit, lookContext);
                Assert.IsFalse(still.passed);
                Assert.That(still.detail, Does.Contain("0.00 deg"));
                target.transform.rotation = Quaternion.Euler(0f, 12f, 0f);
                var looked = RuntimeChecks.Evaluate(orbit, lookContext);
                Assert.IsTrue(looked.passed, looked.detail);
                Assert.That(looked.actual, Does.Contain("12.00"));
                Assert.IsFalse(string.IsNullOrEmpty(looked.expected));

                // Jump and landing: observed grounding transitions, including a
                // truthful failure when no CharacterController exists.
                var jump = TutorGameplayVerification.CreatePlan("jump", "jump-arc", name).cases[0];
                bool grounded = false;
                var groundedOverride = new RuntimeChecks.Context {Grounded = _ => grounded};
                var airborne = RuntimeChecks.Evaluate(jump.assertions[0], groundedOverride);
                Assert.IsTrue(airborne.passed, airborne.detail);
                var landed = RuntimeChecks.Evaluate(jump.assertions[1], groundedOverride);
                Assert.IsFalse(landed.passed, "A still-airborne actor must not pass the landing assertion.");
                grounded = true;
                Assert.IsTrue(RuntimeChecks.Evaluate(jump.assertions[1], groundedOverride).passed);
                Assert.IsFalse(RuntimeChecks.Evaluate(jump.assertions[0], groundedOverride).passed);
                var missingController = RuntimeChecks.Evaluate(jump.assertions[0], new RuntimeChecks.Context());
                Assert.IsFalse(missingController.passed);
                Assert.That(missingController.detail, Does.Contain("Missing CharacterController"));

                // Camera-relative movement: rotated camera axes, not a fixed world diagonal.
                camera.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                var relative = TutorGameplayVerification.CreatePlan("camera", "camera-relative", name).cases[0].assertions[0];
                relative.reference = cameraName;
                var moveContext = new RuntimeChecks.Context {Position = _ => Vector3.zero};
                Vector3 direction = camera.transform.forward + camera.transform.right;
                target.transform.position = direction.normalized * .3f;
                var aligned = RuntimeChecks.Evaluate(relative, moveContext);
                Assert.IsTrue(aligned.passed, aligned.detail);
                Assert.That(aligned.detail, Does.Contain("relative to " + cameraName));
                target.transform.position = Vector3.forward * .3f;
                var wrongAxis = RuntimeChecks.Evaluate(relative, moveContext);
                Assert.IsFalse(wrongAxis.passed, "A fixed world diagonal must fail after the camera rotates.");
                Assert.That(wrongAxis.likelyCause, Does.Contain("camera").IgnoreCase);

                relative.reference = Unique("MissingCamera");
                var missingReference = RuntimeChecks.Evaluate(relative, moveContext);
                Assert.IsFalse(missingReference.passed);
                Assert.That(missingReference.detail, Does.Contain("No matching scene object"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camera);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void LessonGuidanceIsActionableForPropertiesAlternativesInputAndHiddenHints()
        {
            string name = Unique("TutorGpGuide");
            var target = new GameObject(name);
            try
            {
                var collider = target.AddComponent<BoxCollider>();
                var trigger = new Lessons.Step {
                    kind = "trigger", target = name, component = "BoxCollider", alternatives = new[] {"SphereCollider"},
                    expected = true, hint = "SECRET_HINT_DO_NOT_DISCLOSE", text = "Turn on the trigger."
                };
                var pack = new Lessons.Pack {id = Unique("gp-guide"), title = "Guide", steps = new[] {trigger}};
                var guide = TutorLessonGuide.For(pack, 0, trigger);
                string how = string.Join(" ", guide.howTo);
                Assert.That(how, Does.Contain("Box Collider or Sphere Collider"));
                Assert.That(TutorLearningPanel.ExpectedText(trigger), Does.Contain("BoxCollider"));
                Assert.That(TutorLearningPanel.ExpectedText(trigger), Does.Contain("enabled trigger=True"));
                collider.isTrigger = true;
                var triggerCheck = Lessons.Evaluate(trigger);
                Assert.IsTrue(triggerCheck.passed);
                string triggerActual = TutorLearningPanel.ActualText(trigger, triggerCheck);
                Assert.That(triggerActual, Does.Contain("BoxCollider"));
                Assert.That(triggerActual, Does.Contain("isTrigger=True"));
                foreach(string text in new[] {guide.title, how, guide.why, triggerActual, TutorLearningPanel.ExpectedText(trigger)})
                    Assert.IsFalse((text ?? "").Contains("SECRET_HINT"));

                var property = new Lessons.Step {
                    kind = "property", target = name, component = "BoxCollider", property = "m_IsTrigger",
                    value = "true", hint = "SECRET_HINT_DO_NOT_DISCLOSE", text = "Enable Is Trigger."
                };
                collider.isTrigger = false;
                var propertyCheck = Lessons.Evaluate(property);
                Assert.IsFalse(propertyCheck.passed);
                string propertyActual = TutorLearningPanel.ActualText(property, propertyCheck);
                Assert.That(propertyActual, Does.Contain(name + " BoxCollider.m_IsTrigger=false"));
                Assert.That(TutorLearningPanel.ExpectedText(property), Does.Contain("property m_IsTrigger=true"));
                collider.isTrigger = true;
                propertyCheck = Lessons.Evaluate(property);
                Assert.IsTrue(propertyCheck.passed);
                Assert.That(TutorLearningPanel.ActualText(property, propertyCheck), Does.Contain("m_IsTrigger=true"));

                var alternatives = new Lessons.Step {kind = "component", target = name, component = "BoxCollider", alternatives = new[] {"SphereCollider"}};
                Assert.AreEqual("Add a BoxCollider or SphereCollider to " + name + ".",
                    TutorLearningPanel.NextAction(alternatives, new Lessons.Check {passed = false, detail = "Missing BoxCollider"}));
                Assert.AreEqual("Remove BoxCollider or SphereCollider from " + name + ".",
                    TutorLearningPanel.NextAction(new Lessons.Step {kind = "componentAbsent", target = name, component = "BoxCollider", alternatives = new[] {"SphereCollider"}},
                        new Lessons.Check {passed = false, detail = "Remove the specified component."}));

                var inputAction = new Lessons.Step {kind = "inputAction", target = "Assets/InputSystem_Actions.inputactions", property = "Move", value = "Vector2"};
                Assert.That(TutorLearningPanel.ExpectedText(inputAction), Does.Contain("Move").And.Contain("Vector2"));
                Assert.AreEqual("Set Move in Assets/InputSystem_Actions.inputactions to Vector2.",
                    TutorLearningPanel.NextAction(inputAction, new Lessons.Check {passed = false, detail = "Check action type and expected control type."}));
                Assert.That(TutorLearningPanel.ActualText(inputAction, new Lessons.Check {passed = false, detail = "Check action type and expected control type."}),
                    Does.Contain("Check action type"));
                var binding = new Lessons.Step {kind = "inputBinding", target = "Assets/InputSystem_Actions.inputactions", property = "Move", value = "<Keyboard>/w", component = "PlayerMovement"};
                Assert.That(TutorLearningPanel.ExpectedText(binding), Does.Contain("<Keyboard>/w"));
                var composite = new Lessons.Step {kind = "inputComposite", target = "Assets/InputSystem_Actions.inputactions", property = "Move", value = "2DVector", alternatives = new[] {"up=<Keyboard>/w", "down=<Keyboard>/s"}};
                Assert.That(TutorLearningPanel.ExpectedText(composite), Does.Contain("2DVector").And.Contain("up=<Keyboard>/w"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
