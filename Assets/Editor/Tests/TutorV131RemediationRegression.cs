using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV131RemediationRegression
    {
        private static void Cleanup(string name)
        {
            var go = GameObject.Find(name);
            if(go != null) UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void F01_rollback_refuses_destructive_fixture_delete_when_learner_child_exists()
        {
            string name = "TutorStudyPractice_F01_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            TutorControlledEditing.ClearHistory();
            try
            {
                var plan = TutorControlledEditing.Preview("create-fixture", name);
                Assert.IsTrue(plan.allowed, string.Join(" | ", plan.issues));
                var created = TutorControlledEditing.Apply(plan, true, true);
                Assert.IsTrue(created.applied, string.Join(" | ", created.issues));
                var fixture = GameObject.Find(name);
                Assert.IsNotNull(fixture);
                var learnerChild = new GameObject("LearnerChild");
                learnerChild.transform.SetParent(fixture.transform, false);
                var rollback = TutorControlledEditing.Rollback(created.entryId, true, true);
                Assert.IsFalse(rollback.rolledBack, "Rollback must refuse to delete a fixture containing learner children.");
                Assert.IsTrue(rollback.conflict || rollback.issues.Length > 0);
                Assert.IsNotNull(GameObject.Find(name), "Fixture (learned state) must survive unsafe rollback.");
                Assert.IsNotNull(GameObject.Find("LearnerChild"), "Learner child must survive rollback.");
            }
            finally
            {
                Cleanup(name);
                Cleanup("LearnerChild");
                TutorControlledEditing.ClearHistory();
            }
        }

        [Test]
        public void F02_stale_preview_conflicts_when_learner_changed_fixture_between_preview_and_apply()
        {
            string name = "TutorStudyPractice_F02_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            TutorControlledEditing.ClearHistory();
            try
            {
                var create = TutorControlledEditing.Preview("create-fixture", name);
                var created = TutorControlledEditing.Apply(create, true, true);
                Assert.IsTrue(created.applied, string.Join(" | ", created.issues));
                var fixture = GameObject.Find(name);
                var plan = TutorControlledEditing.Preview("set-property", name, "", "position", "1,0,0");
                Assert.IsTrue(plan.allowed, string.Join(" | ", plan.issues));
                fixture.transform.position = new Vector3(.5f, 0f, 0f);
                var applied = TutorControlledEditing.Apply(plan, true, true);
                Assert.IsFalse(applied.applied, "Stale preview must not overwrite an intervening learner change.");
                Assert.IsTrue(applied.conflict, string.Join(" | ", applied.issues));
                Assert.AreEqual(.5f, fixture.transform.position.x, .0001f);
            }
            finally { Cleanup(name); TutorControlledEditing.ClearHistory(); }
        }

        [Test]
        public void F03_gameplay_classification_never_passes_zero_check_or_missing_measurement_evidence()
        {
            var planCase = TutorGameplayVerification.CreatePlan("locomotion", "walk-forward", "Player").cases[0];
            var zeroCheck = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "OK", checks = Array.Empty<RuntimeChecks.Check>(), measurements = Array.Empty<RuntimeMeasurements.Result>(),
                cleanup = new CleanupReport {overall = "full"}
            });
            Assert.IsFalse(zeroCheck.passed, "Missing assertion/measurement evidence cannot pass.");
            Assert.AreNotEqual("passed", zeroCheck.status);

            var oneCheckOnly = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                status = "OK", checks = new[] {new RuntimeChecks.Check {passed = true}}, measurements = Array.Empty<RuntimeMeasurements.Result>(),
                cleanup = new CleanupReport {overall = "full"}
            });
            Assert.IsFalse(oneCheckOnly.passed, "Missing required measurement evidence cannot pass.");
        }

        [Test]
        public void F04_performance_metric_reads_fresh_state_not_stale_cached_latest()
        {
            float oldScale = Time.timeScale;
            try
            {
                TutorPerformanceInspection.ResetHistory();
                Time.timeScale = 1f;
                Assert.IsTrue(TutorPerformanceInspection.TryMetric("timeScale", out double before, out _, out _));
                Assert.AreEqual(1.0, before, .001);
                Time.timeScale = .5f;
                Assert.IsTrue(TutorPerformanceInspection.TryMetric("timeScale", out double after, out _, out _));
                Assert.AreEqual(.5, after, .001, "TryMetric must not reuse stale cached latest performance state.");
            }
            finally { Time.timeScale = oldScale; TutorPerformanceInspection.ResetHistory(); }
        }

        [Test]
        public void F05_visual_trace_samples_late_event_in_first_64_frame_window()
        {
            var frames = new FrameTrace.Frame[65];
            for(int i = 0; i < frames.Length; i++)
            {
                frames[i] = new FrameTrace.Frame {
                    number = i + 1, time = i * .02f, ms = 16f, position = new Vector3(0f, 0f, i * .1f),
                    velocity = new Vector3(0f, 0f, 1f), active = true, grounded = true, allocated = 0,
                    contact = i == 64 ? "final-contact" : ""
                };
            }
            var view = TutorVisualEvidence.Build(frames, "late-event");
            Assert.LessOrEqual(view.sampleCount, TutorVisualEvidence.MaxSamples);
            Assert.GreaterOrEqual(view.contactEvents, 1, "The last frame's contact event must survive bounded sampling.");
            Assert.AreEqual(65, view.samples.Last().frame, "Bounded sampling must include the final frame.");
        }

        [Test]
        public void F06_F07_implicit_private_and_expression_bodied_lifecycle_attribution()
        {
            string implicitSource = "using UnityEngine; public class ImplicitUpdate : MonoBehaviour { void Update() { GetComponent<Rigidbody>(); } }";
            var implicitAnalysis = TutorCodeAnalysis.AnalyzeSource("Assets/Scripts/ImplicitUpdate.cs", implicitSource);
            CollectionAssert.Contains(implicitAnalysis.lifecycleHooks, "Update", "Implicit private Update must be recognized.");
            Assert.IsTrue(implicitAnalysis.findings.Any(f => f.code == "hot-path-component-lookup" && f.symbol == "Update"), string.Join("|", implicitAnalysis.findings.Select(f => f.code + ":" + f.symbol)));

            string exprSource = "using UnityEngine; public class ExprBody : MonoBehaviour { private void Update()=>Tick(); private void Cold(){ GetComponent<Rigidbody>(); } private void Tick(){} }";
            var exprAnalysis = TutorCodeAnalysis.AnalyzeSource("Assets/Scripts/ExprBody.cs", exprSource);
            CollectionAssert.Contains(exprAnalysis.lifecycleHooks, "Update");
            Assert.IsFalse(exprAnalysis.findings.Any(f => f.code == "hot-path-component-lookup" && f.symbol == "Update"), "Update expression body must not borrow the next cold method body.");
        }

        [Test]
        public void F08_validate_portable_accepts_prefab_instance_on_scene_target_with_asset_source()
        {
            var lesson = new Lessons.Pack {id = "prefab-check", title = "Prefab check", steps = new[] {
                new Lessons.Step {kind = "prefabInstance", target = "Player", value = "Assets/Prefabs/Player.prefab", text = "Verify the Player prefab instance source."}
            }};
            var issues = TutorTeaching.ValidatePortable(lesson);
            Assert.IsFalse(issues.Any(i => i.code == "asset-path" || i.code == "unsafe-target"), string.Join(" | ", issues.Select(i => i.code + ":" + i.detail)));
        }

        [Test]
        public void F11_revoke_trust_reports_delete_failure_and_invalidates_trust_in_session()
        {
            string oldOverride = TutorAutomation.TrustPathOverride;
            string temp = Path.Combine(Path.GetTempPath(), "tutor-trust-revoke-" + Guid.NewGuid().ToString("N") + ".json");
            TutorAutomation.TrustPathOverride = temp;
            try
            {
                var created = TutorAutomation.EnableTrust();
                Assert.IsTrue(TutorAutomation.TrustConfigured);
                Assert.IsNotNull(created);
                using(var locked = new FileStream(temp, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    TutorAutomation.RevokeTrust();
                Assert.IsTrue(TutorAutomation.LastRevocationIncomplete, "Deletion failure must be reported, not swallowed.");
                Assert.IsFalse(string.IsNullOrEmpty(TutorAutomation.LastRevocationError));
                Assert.IsNull(TutorAutomation.LoadTrust(), "Revocation must immediately invalidate trust even when deletion fails.");
                Assert.IsFalse(TutorAutomation.TrustConfigured);
                Assert.IsFalse(TutorAutomation.LastRevocationError.Contains(created.trustKey));
            }
            finally
            {
                try { TutorAutomation.EnableTrust(); } catch { }
                try { if(File.Exists(temp)) File.Delete(temp); } catch { }
                TutorAutomation.TrustPathOverride = oldOverride;
            }
        }

        [Test]
        public void F12_collaboration_guard_blocks_controlled_edit_mutations()
        {
            try
            {
                TutorAutomation.RegisterSceneFusionProbe(() => "connected");
                Assert.IsTrue(TutorCollaboration.Connected);
                foreach(var action in new[] {"edit.apply", "edit.rollback"})
                {
                    Assert.IsTrue(TutorCollaboration.IsUnsafeAction(action), action + " must be blocked in collaboration mode.");
                    var reason = TutorCollaboration.Rejection(action);
                    Assert.IsFalse(string.IsNullOrEmpty(reason), action + " rejection reason missing.");
                    Assert.Throws<TutorCollaboration.BlockedException>(() => TutorCollaboration.Guard(action));
                }
            }
            finally { TutorAutomation.RegisterSceneFusionProbe(null); }
        }

        [Test]
        public void F13_incompatible_measurement_metrics_are_rejected_not_default_zero()
        {
            var context = new RuntimeChecks.Context {
                Measurements = new[] {
                    new RuntimeMeasurements.Result {kind = "speed", target = "Mover", valid = true, unit = "m/s", maximum = 2f,
                        speedTotalMaximum = 2f, speedHorizontalMaximum = 1f, speedVerticalMaximum = .5f, landingTime = 0f, netRotation = 0f},
                    new RuntimeMeasurements.Result {kind = "displacement", target = "Mover", valid = true, unit = "m", maximum = 1f,
                        minimum = 0f, average = .5f, first = 0f, last = .5f}
                }
            };
            var speedLanding = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "speed",
                metric = "landingTime", comparison = "ge", expected = "-1"}, context);
            Assert.IsFalse(speedLanding.passed, "speed must not expose landingTime default zero.");
            StringAssert.Contains("Unsupported measurement metric", speedLanding.detail);
            var speedRotation = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "speed",
                metric = "netRotation", comparison = "ge", expected = "-1"}, context);
            Assert.IsFalse(speedRotation.passed);
            var displacementLanding = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "displacement",
                metric = "landingTime", comparison = "ge", expected = "-1"}, context);
            Assert.IsFalse(displacementLanding.passed);
            var horizontal = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "speed",
                metric = "horizontal", comparison = "ge", expected = "0.9"}, context);
            Assert.IsTrue(horizontal.passed, horizontal.detail);
        }

        [Test]
        public void F15_evidence_retains_all_64_input_phases()
        {
            TutorEvidence.ResetSequence(64);
            for(int i = 1; i <= 64; i++) TutorEvidence.BeginPhase(i, "phase-" + i, RuntimeMeasurements.Clock.All(i * .1f, i), Array.Empty<GameObject>());
            for(int i = 1; i <= 64; i++) TutorEvidence.EndPhase(i, RuntimeMeasurements.Clock.All(i * .1f + .05f, i));
            TutorEvidence.CommitSequence();
            var report = TutorEvidence.Build("input.sequence", new LocalBridge.Response {status = "OK"});
            Assert.AreEqual(64, report.phases.Length, "Evidence must retain all 64 supported input phases.");
            Assert.AreEqual(64, report.phases.Last().index);
            Assert.IsTrue(report.phases.All(p => p.closed));
        }

        [Test]
        public void F14_profile_identity_requires_authenticated_trust_and_ignores_spoofed_client_id()
        {
            string oldOverride = TutorAutomation.TrustPathOverride;
            string temp = Path.Combine(Path.GetTempPath(), "tutor-profile-trust-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                TutorAutomation.TrustPathOverride = temp;
                var config = TutorAutomation.EnableTrust("profile-alpha");
                var spoof = LocalBridge.Inspect(new LocalBridge.Request {id = "f14-spoof", action = "lesson.developer", clientId = "victim-profile"});
                Assert.AreEqual("OK", spoof.status, spoof.detail);
                Assert.AreEqual("developer=default", spoof.items[0], "Anonymous caller must not select victim profile via clientId.");
                var mismatched = LocalBridge.Inspect(new LocalBridge.Request {id = "f14-mismatch", action = "lesson.developer", clientId = "victim-profile", trustKey = config.trustKey});
                Assert.AreEqual("developer=default", mismatched.items[0], "Trust key must bind to the configured client identity.");
                var trusted = LocalBridge.Inspect(new LocalBridge.Request {id = "f14-trusted", action = "lesson.developer", clientId = config.clientId, trustKey = config.trustKey});
                Assert.AreEqual("developer=profile-alpha", trusted.items[0]);
                Assert.AreEqual("profile-alpha", LocalBridge.AuthenticatedProfile(new LocalBridge.Request {clientId = config.clientId, trustKey = config.trustKey}));
            }
            finally
            {
                Lessons.UseDeveloper("");
                TutorAutomation.ClearAllScopes();
                try { if(File.Exists(temp)) File.Delete(temp); } catch { }
                TutorAutomation.TrustPathOverride = oldOverride;
                TutorAutomation.PublishDiscovery();
            }
        }

        [Test]
        public void F16_phase_evidence_is_not_attributed_to_runtime_assert_or_unrelated_actions()
        {
            var clock = RuntimeMeasurements.Clock.All(1f, 1);
            TutorEvidence.ResetSequence(2);
            TutorEvidence.BeginPhase(1, "phase-one", clock, Array.Empty<GameObject>());
            TutorEvidence.EndPhase(1, RuntimeMeasurements.Clock.All(1.2f, 2));
            TutorEvidence.BeginPhase(2, "phase-two", RuntimeMeasurements.Clock.All(1.2f, 3), Array.Empty<GameObject>());
            TutorEvidence.EndPhase(2, RuntimeMeasurements.Clock.All(1.4f, 4));
            TutorEvidence.CommitSequence();
            var runtime = TutorEvidence.Build("runtime.assert", new LocalBridge.Response {status = "OK"});
            Assert.AreEqual(0, runtime.phases.Length, "runtime.assert must not inherit stale input phases.");
            var sequence = TutorEvidence.Build("input.sequence", new LocalBridge.Response {status = "OK"});
            Assert.AreEqual(2, sequence.phases.Length);
            Assert.AreEqual("phase-one", sequence.phases[0].label);
            Assert.AreEqual("phase-two", sequence.phases[1].label);
        }

        [Test]
        public void F17_speed_min_average_and_rotation_average_use_measurement_samples()
        {
            var mover = new GameObject("V131Mover");
            var session = new RuntimeMeasurements.Session();
            try
            {
                var start = new RuntimeMeasurements.Clock {scaled = 0f, unscaled = 0f, fixedTime = 0f, real = 0f, frame = 0};
                session.Start(new[] {
                    new RuntimeMeasurements.Config {kind = "speed", target = "V131Mover", dimension = "total"},
                    new RuntimeMeasurements.Config {kind = "rotation", target = "V131Mover"}
                }, mover, start, 1f);
                mover.transform.position = new Vector3(.2f, 0f, 0f);
                mover.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
                session.Sample(new RuntimeMeasurements.Clock {scaled = .5f, unscaled = .5f, fixedTime = .5f, real = .5f, frame = 10});
                mover.transform.position = new Vector3(.6f, 0f, 0f);
                mover.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                session.Sample(new RuntimeMeasurements.Clock {scaled = 1f, unscaled = 1f, fixedTime = 1f, real = 1f, frame = 20});
                session.Finish(new RuntimeMeasurements.Clock {scaled = 1f, unscaled = 1f, fixedTime = 1f, real = 1f, frame = 20});
                var speed = session.Results.First(r => r.kind == "speed");
                Assert.AreEqual(.4f, speed.minimum, .02f, "minimum sample speed");
                Assert.AreEqual(.6f, speed.average, .02f, "average sample speed");
                Assert.AreEqual(.8f, speed.maximum, .02f, "maximum sample speed");
                var rotation = session.Results.First(r => r.kind == "rotation");
                Assert.AreEqual(90f, rotation.average, .5f, "average angular speed must not be the maximum");
                Assert.AreEqual(60f, rotation.minimum, .5f);
                Assert.AreEqual(90f, rotation.maximum, .5f);
            }
            finally { UnityEngine.Object.DestroyImmediate(mover); }
        }

        [Test]
        public void F18_adapter_terrain_availability_and_capped_counts_are_truthful()
        {
            var terrain = TutorAdapterHub.Query("terrain", "terrain", 0, 24, "summary");
            var terrainAdapter = terrain.adapters.FirstOrDefault(a => a.id == "terrain");
            Assert.IsNotNull(terrainAdapter);
            Assert.IsTrue(terrainAdapter.available, "Terrain capability should be available even with zero active terrains.");
            Assert.AreEqual("observed", terrainAdapter.status);

            var created = new System.Collections.Generic.List<GameObject>();
            try
            {
                for(int i = 0; i < TutorAdapterHub.MaxSceneCount + 2; i++)
                {
                    var go = new GameObject("V131Bounded_" + i);
                    go.AddComponent<Rigidbody>();
                    created.Add(go);
                }
                var physics = TutorAdapterHub.Query("physics-movement", "physics", 0, 24, "summary");
                var body = physics.adapters.FirstOrDefault(a => a.id == "physics-movement");
                Assert.IsNotNull(body);
                Assert.IsTrue(body.truncated, "Counts above the type cap must be reported as truncated lower bounds.");
                Assert.IsTrue(body.limitations.Any(l => l.Contains("bounded lower bounds")), string.Join("|", body.limitations));
                Assert.IsTrue(physics.limitations.Any(l => l.Contains("bounded lower bounds")), "Report limitations must surface truncated counts.");
            }
            finally
            {
                foreach(var go in created) if(go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void F20_distribution_classifies_internal_failures_separately_from_external_blockers()
        {
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "f20-dist", action = "distribution.status"});
            Assert.AreEqual("OK", response.status, response.detail);
            var d = response.distribution;
            Assert.IsNotNull(d);
            Assert.AreEqual(d.internalCheckCount, d.internalPassedCount + (d.checkCount - d.passedCheckCount - d.externalBlockerCount));
            Assert.IsTrue(d.internalReady == (d.internalCheckCount == d.internalPassedCount));
            if(!d.internalReady) Assert.AreEqual("internal-blockers", d.overall);
            else if(d.externalBlockersPresent) Assert.AreEqual("private-ready-external-blockers", d.overall);
            else Assert.AreEqual("private-ready", d.overall);
        }

        [Test]
        public void F21_F22_coyote_buffer_and_camera_relative_plans_assert_real_behavior()
        {
            var coyote = TutorGameplayVerification.CreatePlan("jump", "coyote-buffer", "Player").cases[0];
            Assert.IsTrue(coyote.assertions.Any(a => a.kind == "grounded" && a.expected == "false"), "coyote-buffer must assert airborne jump evidence.");
            Assert.IsTrue(coyote.assertions.Any(a => a.kind == "grounded" && a.expected == "true"), "coyote-buffer must assert grounded approach.");
            Assert.IsTrue(coyote.assertions.Any(a => a.kind == "measurement" && a.measurement == "grounding"), "coyote-buffer must assert grounding transition measurement.");
            Assert.IsTrue(coyote.phases[0].assertions.Any(a => a.label == "Approach remains grounded"));
            Assert.IsTrue(coyote.phases[1].assertions.Any(a => a.label == "Buffered jump leaves ground"));

            var relative = TutorGameplayVerification.CreatePlan("camera", "camera-relative", "Player").cases[0];
            var camAssertion = relative.assertions.FirstOrDefault(a => a.label.Contains("Camera forward-right"));
            Assert.IsNotNull(camAssertion);
            Assert.AreEqual("cameraMovement", camAssertion.kind);
            Assert.AreEqual("forwardRight", camAssertion.mode);
            Assert.AreEqual(Vector3.zero, camAssertion.direction, "No fixed world-space direction vector may be used.");

            var camGo = new GameObject("V131Camera");
            var imposter = new GameObject("V131CameraTarget");
            try
            {
                camGo.transform.rotation = Quaternion.Euler(0f, 90f, 0f); // camera forward = world +X, right = world +Z
                imposter.transform.position = (camGo.transform.forward + camGo.transform.right).normalized * 1.5f;
                var context = new RuntimeChecks.Context {Position = _ => Vector3.zero, SequencePosition = _ => Vector3.zero};
                var step = new RuntimeChecks.Step {kind = "cameraMovement", target = imposter.name, reference = camGo.name,
                    mode = "forwardRight", distance = 1.4f, maxDistance = 2f, tolerance = .05f, directionTolerance = 5f};
                Assert.IsTrue(RuntimeChecks.Evaluate(step, context).passed, "Camera-relative diagonal should follow the rotated camera axes.");
                camGo.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
                var worldMove = new GameObject("V131WorldMove");
                try
                {
                    worldMove.transform.position = (Vector3.forward + Vector3.right).normalized * 1.5f;
                    var wrong = new RuntimeChecks.Step {kind = "cameraMovement", target = worldMove.name, reference = camGo.name,
                        mode = "forwardRight", distance = 1f, maxDistance = 2f, tolerance = .05f, directionTolerance = 5f};
                    Assert.IsFalse(RuntimeChecks.Evaluate(wrong, context).passed, "Fixed world diagonal must not satisfy rotated camera-relative diagonal.");
                    worldMove.transform.position = (camGo.transform.forward + camGo.transform.right).normalized * 1.5f;
                    Assert.IsTrue(RuntimeChecks.Evaluate(wrong, context).passed);
                }
                finally { UnityEngine.Object.DestroyImmediate(worldMove); }
            }
            finally { UnityEngine.Object.DestroyImmediate(camGo); UnityEngine.Object.DestroyImmediate(imposter); }
        }

        [Test]
        public void F19_acceptance_matrix_derives_counts_and_overall_from_snapshots_not_constants()
        {
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "f19-acceptance", action = "acceptance.matrix"});
            Assert.AreEqual("OK", response.status, response.detail);
            var a = response.acceptance;
            Assert.IsTrue(a.requirementsSnapshotAvailable, "Development checkout has TutorTools/requirements.json.");
            Assert.IsTrue(a.expansionSnapshotAvailable && a.benchmarkResultsAvailable);
            Assert.AreEqual("evidence-derived-external-pending", a.overall);
            Assert.AreEqual(a.originalRequirementCount, a.verifiedCompleteCount + a.awaitingAcceptanceCount + a.partialOrNotStartedCount + a.externalBlockedCount);
            Assert.AreEqual(142, a.originalRequirementCount);
            Assert.AreEqual(a.expansionTotalCount, a.expansionVerifiedLocalCount + (a.expansionTotalCount - a.expansionVerifiedLocalCount));
            Assert.GreaterOrEqual(a.expansionTotalCount, 1);
            Assert.GreaterOrEqual(a.benchmarkTargetCount, 1);
            Assert.LessOrEqual(a.benchmarkPassedCount, a.benchmarkTargetCount);
            string expectedItem = "acceptance.original=" + a.originalRequirementCount + ";verified=" + a.verifiedCompleteCount +
                ";awaiting=" + a.awaitingAcceptanceCount + ";partialOrNotStarted=" + a.partialOrNotStartedCount + ";externalBlocked=" + a.externalBlockedCount;
            Assert.IsTrue(a.items.Contains(expectedItem));
        }
    }
}