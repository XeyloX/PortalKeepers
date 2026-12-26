using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TutorStudy;
using UnityEditor;
using UnityEngine;

public sealed class TutorV16Regression
{
    private static string Root => Path.Combine(Application.dataPath, "../Library/TutorStudy");
    private static string NewId() => Guid.NewGuid().ToString("N");

    [Test]
    public void InspectionScopesReturnBoundedStructuredEvidenceWithoutSceneWrites()
    {
        var expected = new[] {"inspect.all", "inspect.capabilities", "inspect.input", "inspect.camera",
            "inspect.settings", "inspect.performance", "inspect.editor", "inspect.assets", "inspect.subsystems", "inspect.collaboration"};
        foreach(var action in expected) Assert.IsTrue(LocalBridge.IsReadOnly(action), action);
        foreach(var action in expected)
        {
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = action});
            Assert.IsNotNull(response.inspection, action);
            Assert.AreEqual("tutor-inspection-1", response.inspection.schema, action);
            Assert.AreEqual(action, response.inspection.scope, action);
            Assert.IsNotNull(response.inspection.evidence, action);
            Assert.Greater(response.inspection.evidence.Length, 0, action);
            Assert.LessOrEqual(response.inspection.evidence.Length, TutorInspection.MaxEvidence, action);
            Assert.LessOrEqual((response.inspection.items ?? Array.Empty<string>()).Length, TutorInspection.MaxEvidence, action);
            Assert.IsTrue(response.status == "OK" || response.status == "FAIL", action + " status " + response.status);
            foreach(var evidence in response.inspection.evidence)
            {
                Assert.IsFalse(string.IsNullOrEmpty(evidence.category), action);
                Assert.IsFalse(string.IsNullOrEmpty(evidence.observation), action);
                Assert.IsFalse(string.IsNullOrEmpty(evidence.source), action);
                Assert.IsFalse(string.IsNullOrEmpty(evidence.timestampUtc), action);
            }
        }
        var input = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.input"});
        Assert.IsTrue((input.inspection.items ?? Array.Empty<string>()).Any(i => i.StartsWith("inputSystem.package=", StringComparison.Ordinal)));
        Assert.IsTrue((input.inspection.items ?? Array.Empty<string>()).Any(i => i.StartsWith("inputSystem.deviceCount=", StringComparison.Ordinal)));
        var camera = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.camera"});
        Assert.IsTrue((camera.inspection.items ?? Array.Empty<string>()).Any(i => i.StartsWith("camera.count=", StringComparison.Ordinal)));
    }

    [Test]
    public void ExtensionInspectionAdapterIsBoundedRedactedAndUnregisterable()
    {
        TutorInspection.RegisterAdapter("v16-secret-check", () => new[] {"token=SUPERSECRET", "state=ok", "line3"});
        try
        {
            Assert.IsTrue(TutorInspection.AdapterNames().Contains("v16-secret-check"));
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.subsystems"});
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsFalse(response.detail.Contains("SUPERSECRET"));
            Assert.IsFalse(string.Join("\n", response.inspection.items ?? Array.Empty<string>()).Contains("SUPERSECRET"));
            Assert.IsFalse(string.Join("\n", response.inspection.evidence.Select(e => e.detail)).Contains("SUPERSECRET"));
        }
        finally { TutorInspection.UnregisterAdapter("v16-secret-check"); }
        Assert.IsFalse(TutorInspection.AdapterNames().Contains("v16-secret-check"));
        Assert.Throws<ArgumentException>(() => TutorInspection.Run("inspect.unknown"));
    }

    [Test]
    public void PendingRequestDiagnosticExcludesTheCurrentlyProcessedRead()
    {
        Directory.CreateDirectory(Root);
        string id = NewId();
        string file = Path.Combine(Root, "read-" + id + ".tmp");
        File.WriteAllText(file, "{}");
        var field = typeof(LocalBridge).GetField("currentProcessingId", BindingFlags.Static | BindingFlags.NonPublic);
        try
        {
            field.SetValue(null, id);
            var pending = TutorAutomation.PendingRequests();
            Assert.IsFalse(pending.Contains("read-" + id), "Current read request must not appear in structured pending requests.");
            var diagnostics = TutorAutomation.Diagnostics();
            Assert.IsFalse(diagnostics.Any(line => line.StartsWith("pendingRequests=", StringComparison.Ordinal) && line.Contains("read-" + id)),
                "Human-readable pendingRequests diagnostic must match structured pending requests.");
        }
        finally
        {
            field.SetValue(null, null);
            if(File.Exists(file)) File.Delete(file);
        }
    }

    [Test]
    public void InspectionReportsFocusCursorAndApplicationContextWithEvidence()
    {
        var response = LocalBridge.Inspect(new LocalBridge.Request { action = "inspect.input" });
        Assert.IsNotNull(response.inspection);
        Assert.IsTrue(response.items.Any(x => x.StartsWith("application.focused=")));
        Assert.IsTrue(response.items.Any(x => x.StartsWith("application.isPlaying=")));
        Assert.IsTrue(response.items.Any(x => x.StartsWith("editor.focusedWindow=")));
        Assert.IsTrue(response.items.Any(x => x.StartsWith("gameViewFocused=")));
        Assert.IsTrue(response.items.Any(x => x.StartsWith("cursor.visible=")));
        var evidence = response.inspection.evidence.FirstOrDefault(e => e.category == "input.focus");
        Assert.IsNotNull(evidence);
        Assert.AreEqual("observed", evidence.status);
        Assert.IsFalse(string.IsNullOrEmpty(evidence.actual));
        Assert.IsFalse(string.IsNullOrEmpty(evidence.source));
        Assert.IsFalse(string.IsNullOrEmpty(evidence.timestampUtc));
    }
        [Test]
        public void CursorAndFocusAssertionsReportStructuredOutcomes()
        {
            var previousLock = Cursor.lockState;
            var previousVisible = Cursor.visible;
            try
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                bool lockedNow = Cursor.lockState == CursorLockMode.Locked;
                string lockedExpected = lockedNow ? "true" : "false";
                var lockedPass = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "cursorLock", label = "locked", target = "InputState", expected = lockedExpected});
                Assert.IsTrue(lockedPass.passed, lockedPass.detail);
                Assert.AreEqual(lockedExpected, lockedPass.expected);
                Assert.AreEqual(lockedExpected, lockedPass.actual);
                Assert.AreEqual("bool", lockedPass.unit);
                Assert.AreEqual("InputState", lockedPass.target);
                Assert.AreEqual("measured", lockedPass.explanationBasis);
                StringAssert.StartsWith("Verified - ", lockedPass.detail);
                var lockedFail = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "cursorLock", target = "InputState", expected = lockedNow ? "false" : "true"});
                Assert.IsFalse(lockedFail.passed);
                Assert.AreEqual("inferred", lockedFail.explanationBasis);
                Assert.IsFalse(string.IsNullOrEmpty(lockedFail.likelyCause));
                string visibleExpected = Cursor.visible ? "true" : "false";
                var visiblePass = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "cursorVisible", target = "InputState", expected = visibleExpected});
                Assert.IsTrue(visiblePass.passed, visiblePass.detail);
                Assert.AreEqual(visibleExpected, visiblePass.actual);
                var visibleFail = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "cursorVisible", target = "InputState", expected = Cursor.visible ? "false" : "true"});
                Assert.IsFalse(visibleFail.passed);
                Assert.AreEqual("inferred", visibleFail.explanationBasis);
                Assert.IsFalse(string.IsNullOrEmpty(visibleFail.likelyCause));
                StringAssert.Contains("Cursor.visible=", visibleFail.detail);
                var invalid = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "cursorLock", target = "InputState", expected = "maybe"});
                Assert.IsFalse(invalid.passed);
                StringAssert.Contains("true or false", invalid.detail);
                var appExpected = Application.isFocused ? "true" : "false";
                var app = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "applicationFocus", target = "Application", expected = appExpected});
                Assert.IsTrue(app.passed, app.detail);
                Assert.AreEqual("bool", app.unit);
                var window = UnityEditor.EditorWindow.focusedWindow;
                var gameExpected = window != null && window.GetType().Name == "GameView" ? "true" : "false";
                var game = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "gameViewFocus", target = "Application", expected = gameExpected});
                Assert.IsTrue(game.passed, game.detail);
                Assert.IsTrue(RuntimeChecks.Supports("cursorLock"));
                Assert.IsTrue(RuntimeChecks.Supports("cursorVisible"));
                Assert.IsTrue(RuntimeChecks.Supports("applicationFocus"));
                Assert.IsTrue(RuntimeChecks.Supports("gameViewFocus"));
            }
            finally
            {
                Cursor.lockState = previousLock;
                Cursor.visible = previousVisible;
            }
        }

        [Test]
        public void YawPitchRollAndCameraRelativeMovementAssertionsWork()
        {
            var camGo = new GameObject("AuditCamera");
            var player = new GameObject("AuditPlayer");
            var rot = new GameObject("AuditRot");
            try
            {
                camGo.transform.position = new Vector3(0, 2, -4);
                camGo.transform.rotation = Quaternion.identity;
                rot.transform.eulerAngles = new Vector3(10, 350, 25);
                Assert.IsTrue(RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = "AuditRot", mode = "yaw", expected = "350", tolerance = 1}).passed);
                Assert.IsTrue(RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = "AuditRot", mode = "pitch", expected = "10", tolerance = 1}).passed);
                Assert.IsTrue(RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = "AuditRot", mode = "roll", expected = "25", tolerance = 1}).passed);
                var wrongYaw = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = "AuditRot", mode = "yaw", expected = "10", tolerance = 1});
                Assert.IsFalse(wrongYaw.passed);
                Assert.AreEqual("degrees", wrongYaw.unit);
                var vectorYaw = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = "AuditRot", mode = "yaw", vector = new Vector3(0, 350, 0), tolerance = 1});
                Assert.IsTrue(vectorYaw.passed, vectorYaw.detail);
                var start = new Vector3(10, 0, 0);
                player.transform.position = start + camGo.transform.forward * .5f;
                var forward = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "cameraMovement", target = "AuditPlayer", reference = "AuditCamera", mode = "forward", vector = start, distance = .4f, maxDistance = 1f, tolerance = .05f, directionTolerance = 5f});
                Assert.IsTrue(forward.passed, forward.detail);
                Assert.AreEqual("m", forward.unit);
                StringAssert.Contains("AuditCamera", forward.detail);
                var wrong = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "cameraMovement", target = "AuditPlayer", reference = "AuditCamera", mode = "right", vector = start, distance = .4f, tolerance = .05f, directionTolerance = 5f});
                Assert.IsFalse(wrong.passed);
                Assert.IsFalse(string.IsNullOrEmpty(wrong.likelyCause));
                Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[] {new RuntimeChecks.Step {kind = "cameraMovement", target = "AuditPlayer", mode = "sideways"}}));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(player);
                UnityEngine.Object.DestroyImmediate(rot);
            }
        }

        [Test]
        public void InputAndCameraInspectionExposeBoundedMotionAndOptionalRigEvidence()
        {
            var input = LocalBridge.Inspect(new LocalBridge.Request {id = "v161-input", action = "inspect.input"});
            Assert.AreEqual("OK", input.status, input.detail);
            var inputText = string.Join("\n", input.inspection.items);
            StringAssert.Contains("input.motionHistory.count=", inputText);
            StringAssert.Contains("input.motionPattern=", inputText);
            StringAssert.Contains("input.observationBound=64 devices, 24 action values, 8 motion samples", inputText);
            var motion = input.inspection.evidence.FirstOrDefault(e => e.category == "input" && e.subject == "InputMotion");
            Assert.IsNotNull(motion, "Expected bounded motion evidence");
            Assert.AreEqual("observed", motion.status);
            var camera = LocalBridge.Inspect(new LocalBridge.Request {id = "v161-camera", action = "inspect.camera"});
            Assert.AreEqual("OK", camera.status, camera.detail);
            var cameraText = string.Join("\n", camera.inspection.items);
            StringAssert.Contains("cinemachine.package=", cameraText);
            StringAssert.Contains("camera.rotationSemantics=", cameraText);
            StringAssert.Contains("camera.safeAlternative=", cameraText);
        }

        [Test]
        public void StructuredDiagnosticEvidenceSeparatesMeasuredObservedInferredAndBlocked()
        {
            var response = new LocalBridge.Response
            {
                status = "FAIL", detail = "one failed check", trusted = false, actionsEnabled = false,
                items = new[] {"runtime.assert"},
                checks = new[]
                {
                    new RuntimeChecks.Check {label = "Measured delta", kind = "movement", component = "Transform", property = "position",
                        target = "Player", expected = ">= 1", actual = "1.5", unit = "m", passed = true,
                        explanation = "Measured displacement was 1.5 m.", explanationBasis = "measured"},
                    new RuntimeChecks.Check {label = "Blocked path", kind = "navigation", target = "Agent", expected = "moving",
                        actual = "stopped", passed = false, explanation = "Agent has no path", explanationBasis = "inferred",
                        likelyCause = "NavMesh not baked"}
                },
                measurements = new[] {new RuntimeMeasurements.Result {kind = "movement", target = "Player", unit = "m",
                    valid = true, minimum = 1.5f, maximum = 1.5f, average = 1.5f, first = 1.5f, last = 1.5f,
                    phase = "phase 1", sampleCount = 3, frameCount = 10}}
            };
            var report = TutorEvidence.Build("input.sequence", response);
            Assert.AreEqual("tutor-evidence-1", report.schema);
            Assert.AreEqual(LocalBridge.Version, report.version);
            Assert.IsTrue(report.bounded);
            Assert.IsTrue(report.bounds.Length > 0);
            Assert.IsNotNull(report.generatedUtc);
            Assert.IsNotNull(report.summary);
            Assert.AreEqual(2, report.checks.Length);
            Assert.IsTrue(report.checks[0].passed);
            Assert.AreEqual("movement", report.checks[0].category);
            Assert.AreEqual("Transform", report.checks[0].component);
            Assert.AreEqual("position", report.checks[0].property);
            Assert.AreEqual("m", report.checks[0].unit);
            Assert.AreEqual("measured", report.checks[0].explanationBasis);
            Assert.AreEqual("navigation", report.checks[1].category);
            Assert.IsTrue(report.checks[1].category != report.checks[0].category);
            Assert.IsTrue(report.categories.Contains("movement") && report.categories.Contains("navigation"));
            Assert.IsTrue(report.values.Any(v => v.component == "Transform" && v.property == "position" && v.actual == "1.5"));
            Assert.IsTrue(report.observations.Any(o => o.Contains("component=Transform") && o.Contains("property=position")));
            Assert.IsTrue(report.explanations.Any(e => e.Contains("Measured displacement")));
            Assert.IsFalse(report.explanations.Any(e => e.Contains("Agent has no path")), "Inferred explanations must not be presented as measurements.");
            Assert.IsTrue(report.hypotheses.Any(h => h.Contains("NavMesh not baked")));
            Assert.AreEqual(1, report.measurements.Length);
            StringAssert.Contains("minimum=1.500", report.measurements[0]);
            Assert.IsTrue(report.prerequisites.Any(x => x.name == "editor" && x.satisfied));
            Assert.IsTrue(report.prerequisites.Any(x => x.name == "scene" && x.satisfied));
            Assert.IsTrue(report.prerequisites.Any(x => x.name == "trusted-request" && !x.satisfied));
            Assert.IsTrue(report.blockedDependents.Any(b => b.prerequisite == "trusted-request"));
            Assert.IsTrue(report.followUpChecks.Any(f => f.label.Contains("Blocked path")));
            Assert.IsTrue(report.followUpChecks.Any(f => f.kind == "prerequisite"));
            Assert.IsTrue(report.followUpChecks.Length <= TutorEvidence.MaxFollowUps);
            Assert.IsTrue(report.logs.Length > 0 && report.logs.Length <= TutorEvidence.MaxLogs);
            Assert.IsTrue(report.values.Length <= TutorEvidence.MaxValues);
            Assert.IsTrue(report.observations.Length <= TutorEvidence.MaxObservations);
        }

        [Test]
        public void RuntimeAssertionInspectionReportsStructuredEvidenceFields()
        {
            var rot = new GameObject("AuditEvidenceRot");
            try
            {
                rot.transform.eulerAngles = new Vector3(0, 90, 0);
                var check = RuntimeChecks.Evaluate(new RuntimeChecks.Step {label = "Yaw evidence", kind = "rotation", target = "AuditEvidenceRot",
                    mode = "yaw", expected = "90", tolerance = 1});
                Assert.IsTrue(check.passed, check.detail);
                Assert.AreEqual("rotation", check.kind);
                Assert.AreEqual("Transform", check.component);
                Assert.AreEqual("rotation", check.property);
                Assert.AreEqual("degrees", check.unit);
                var r = TutorEvidence.Build("runtime.assert", new LocalBridge.Response {status = "OK", checks = new[] {check}});
                Assert.AreEqual("runtime.assert", r.action);
                Assert.AreEqual("OK", r.status);
                Assert.AreEqual(1, r.checks.Length);
                Assert.AreEqual("rotation", r.checks[0].kind);
                Assert.AreEqual("Transform", r.checks[0].component);
                Assert.AreEqual("rotation", r.checks[0].property);
                Assert.AreEqual("transform", r.checks[0].category);
                Assert.AreEqual("degrees", r.checks[0].unit);
                Assert.AreEqual("measured", r.checks[0].explanationBasis);
                Assert.IsTrue(r.values.Any(v => v.kind == "rotation" && v.target == "AuditEvidenceRot" && v.actual != null));
                Assert.IsTrue(r.prerequisites.Any(p => p.name == "scene" && p.satisfied));
                Assert.IsTrue(r.logs.Length > 0);
            }
            finally { UnityEngine.Object.DestroyImmediate(rot); }
        }

        [Test]
        public void ProjectSettingsUnifiedInspectionAndConfigurationAssertionsWork()
        {
            var report = TutorProjectInspection.Build();
            Assert.AreEqual("tutor-project-settings-1", report.schema);
            Assert.IsTrue(report.readOnly && report.bounded);
            Assert.Greater(report.entries.Length, 30);
            Assert.LessOrEqual(report.entries.Length, TutorProjectInspection.MaxEntries);
            string text = string.Join("\n", report.entries.Select(e => e.key + "=" + e.value));
            StringAssert.Contains("player.productName=", text);
            StringAssert.Contains("physics.gravity=", text);
            StringAssert.Contains("physics2d.gravity=", text);
            StringAssert.Contains("time.fixedDeltaTime=", text);
            StringAssert.Contains("quality.currentName=", text);
            StringAssert.Contains("graphics.currentRenderPipeline=", text);
            StringAssert.Contains("build.activeTarget=", text);
            StringAssert.Contains("editor.enterPlayModeOptionsEnabled=", text);
            StringAssert.Contains("tags.count=", text);
            StringAssert.Contains("packages.registeredCount=", text);
            Assert.IsTrue(report.platformOverrides.Length > 0);
            Assert.LessOrEqual(report.platformOverrides.Length, TutorProjectInspection.MaxOverrides);
            Assert.LessOrEqual(report.packages.Length, TutorProjectInspection.MaxPackages);
            Assert.IsTrue(TutorProjectInspection.Keys.Contains("player.productName"));
            Assert.IsTrue(TutorProjectInspection.TryValue("time.fixedDeltaTime", out string fixedStep, out string scope, out string source));
            Assert.AreEqual("time", scope);
            Assert.AreEqual("Time", source);
            Assert.IsTrue(float.TryParse(fixedStep, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _));

            var eq = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "projectSetting", target = "player.productName", expected = PlayerSettings.productName});
            Assert.IsTrue(eq.passed, eq.detail);
            Assert.AreEqual("ProjectSettings", eq.component);
            Assert.AreEqual("projectsetting", eq.kind);
            Assert.AreEqual("player.productName", eq.property);
            var min = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "projectSettingAtLeast", target = "time.fixedDeltaTime", expected = "0.00001", tolerance = 0.00001f});
            Assert.IsTrue(min.passed, min.detail);
            var max = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "projectSettingAtMost", target = "quality.nameCount", expected = "100"});
            Assert.IsTrue(max.passed, max.detail);
            var missing = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "projectSetting", target = "no.such.setting", expected = "x"});
            Assert.IsFalse(missing.passed);
            Assert.IsFalse(string.IsNullOrEmpty(missing.likelyCause));
            var numeric = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "projectSettingAtLeast", target = "time.fixedDeltaTime", expected = "999"});
            Assert.IsFalse(numeric.passed);
            Assert.IsFalse(string.IsNullOrEmpty(numeric.likelyCause));

            var inspection = LocalBridge.Inspect(new LocalBridge.Request {id = "v163-settings", action = "inspect.settings"});
            Assert.AreEqual("OK", inspection.status, inspection.detail);
            Assert.IsNotNull(inspection.evidence);
            string settingsText = string.Join("\n", inspection.inspection.items);
            StringAssert.Contains("project.schema=tutor-project-settings-1", settingsText);
            StringAssert.Contains("project.entryCount=", settingsText);
            StringAssert.Contains("project.platformOverrideCount=", settingsText);
            StringAssert.Contains("project.activePlatform=", settingsText);
            StringAssert.Contains("project.package[0]=", settingsText);
            Assert.IsTrue(inspection.inspection.evidence.Any(e => e.category == "settings" && e.subject == "ProjectSettings"));
            Assert.IsTrue(inspection.inspection.evidence.Any(e => e.category == "settings" && e.subject == "Packages"));
        }

        [Test]
        public void PerformanceInspectionSamplesAndThresholdAssertionsWork()
        {
            TutorPerformanceInspection.ResetHistory();
            var first = LocalBridge.Inspect(new LocalBridge.Request {id = "v164-perf-1", action = "inspect.performance"});
            Assert.AreEqual("OK", first.status, first.detail);
            Assert.IsNotNull(first.inspection.performance);
            var p1 = first.inspection.performance;
            Assert.AreEqual("tutor-performance-1", p1.schema);
            Assert.IsTrue(p1.readOnly && p1.bounded);
            Assert.GreaterOrEqual(p1.fps, 0);
            Assert.Greater(p1.managedBytes, 0);
            Assert.AreEqual(1, p1.sampleCount);
            Assert.IsFalse(p1.comparison.hasBaseline);
            var text1 = string.Join("\n", first.inspection.items);
            StringAssert.Contains("performance.schema=tutor-performance-1", text1);
            StringAssert.Contains("performance.fps=", text1);
            StringAssert.Contains("performance.memory.managedBytes=", text1);
            StringAssert.Contains("performance.gc.gen0=", text1);
            StringAssert.Contains("performance.samples.count=1", text1);
            Assert.IsTrue(first.inspection.evidence.Any(e => e.category == "performance" && e.subject == "FrameTiming"));
            Assert.IsTrue(first.inspection.evidence.Any(e => e.category == "performance" && e.subject == "Comparison"));

            var second = LocalBridge.Inspect(new LocalBridge.Request {id = "v164-perf-2", action = "inspect.performance"});
            Assert.AreEqual("OK", second.status, second.detail);
            var p2 = second.inspection.performance;
            Assert.AreEqual(2, p2.sampleCount);
            Assert.IsTrue(p2.comparison.hasBaseline);
            StringAssert.Contains("fps delta", p2.comparison.summary);
            for(int i = 0; i < 12; i++) LocalBridge.Inspect(new LocalBridge.Request {id = "v164-perf-ring-" + i, action = "inspect.performance"});
            Assert.AreEqual(TutorPerformanceInspection.MaxSamples, TutorPerformanceInspection.Latest.sampleCount);
            Assert.AreEqual(TutorPerformanceInspection.MaxSamples, TutorPerformanceInspection.Latest.samples.Length);

            double metric; string unit, detail;
            Assert.IsTrue(TutorPerformanceInspection.TryMetric("managedBytes", out metric, out unit, out detail));
            Assert.AreEqual("bytes", unit);
            Assert.Greater(metric, 0);
            Assert.IsFalse(TutorPerformanceInspection.TryMetric("unknownMetric", out metric, out unit, out detail));
            var pass = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "performanceAtLeast", target = "managedBytes", expected = "1"});
            Assert.IsTrue(pass.passed, pass.detail);
            Assert.AreEqual("RuntimePerformance", pass.component);
            Assert.AreEqual("managedBytes", pass.property);
            var fail = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "performanceAtMost", target = "managedBytes", expected = "1"});
            Assert.IsFalse(fail.passed);
            Assert.IsFalse(string.IsNullOrEmpty(fail.likelyCause));
            var eq = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "performanceEquals", target = "timeScale", expected = "1", tolerance = .001f});
            Assert.IsTrue(eq.passed, eq.detail);
            var bad = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "performanceAtLeast", target = "unknownMetric", expected = "1"});
            Assert.IsFalse(bad.passed);
            var nonNumeric = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "performanceAtLeast", target = "managedBytes", expected = "nope"});
            Assert.IsFalse(nonNumeric.passed);
        }

        [Test]
        public void EditorInspectionReportsReadOnlyConsoleHierarchyViewsUndoAssetsAndPrefabs()
        {
            bool dirtyBefore = UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty;
            var selectedBefore = UnityEditor.Selection.activeObject;
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v165-editor", action = "inspect.editor"});
            Assert.AreEqual("OK", response.status, response.detail);
            var r = response.inspection != null ? response.inspection.editorDetails : null;
            Assert.IsNotNull(r, "inspect.editor must return structured tutor-editor-inspection-1 details.");
            Assert.AreEqual("tutor-editor-inspection-1", r.schema);
            Assert.AreEqual(LocalBridge.Version, r.version);
            Assert.IsTrue(r.bounded, "Editor diagnostics must declare bounded collection.");
            Assert.GreaterOrEqual(r.bounds.Length, 8);
            Assert.Greater(r.hierarchyCount, 0);
            Assert.AreEqual(r.hierarchyCount, r.hierarchy.Length);
            Assert.LessOrEqual(r.hierarchyCount, TutorEditorInspection.MaxHierarchy);
            Assert.AreEqual(TutorEditorInspection.MaxHierarchy, r.hierarchyLimit);
            Assert.IsNotNull(r.console);
            Assert.LessOrEqual(r.console.Length, TutorEditorInspection.MaxConsole);
            Assert.IsNotNull(r.gameView);
            Assert.IsNotNull(r.sceneView);
            Assert.IsNotNull(r.selection);
            Assert.IsNotNull(r.undo);
            Assert.IsNotNull(r.assets);
            Assert.LessOrEqual(r.assets.Length, TutorEditorInspection.MaxAssets);
            Assert.IsNotNull(r.prefabInstances);
            Assert.LessOrEqual(r.prefabInstances.Length, TutorEditorInspection.MaxPrefabInstances);
            Assert.IsNotNull(r.properties);
            Assert.LessOrEqual(r.properties.Length, TutorEditorInspection.MaxProperties);
            Assert.AreEqual("idle", r.lastCompilationState == "compiling" && !r.compiling ? "bad" : "idle");
            Assert.LessOrEqual(r.missingScriptObjects.Length, TutorEditorInspection.MaxScriptIssues);
            Assert.LessOrEqual(r.brokenReferenceObjects.Length, TutorEditorInspection.MaxReferenceIssues);
            var text = string.Join("\n", response.inspection.items);
            StringAssert.Contains("editor.details.schema=tutor-editor-inspection-1", text);
            StringAssert.Contains("editor.hierarchy.count=", text);
            StringAssert.Contains("editor.gameView.available=", text);
            StringAssert.Contains("editor.sceneView.available=", text);
            StringAssert.Contains("editor.undo.dirty=", text);
            StringAssert.Contains("editor.assets.sampled=", text);
            StringAssert.Contains("editor.prefabs.instances=", text);
            Assert.IsTrue(response.inspection.evidence.Any(e => e.subject == "EditorDiagnostics"));
            Assert.AreEqual(dirtyBefore, UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty, "Inspection must not dirty the scene.");
            Assert.AreSame(selectedBefore, UnityEditor.Selection.activeObject, "Inspection must not alter selection.");
            var described = TutorEditorInspection.Describe(r);
            StringAssert.Contains("editor.details.schema=tutor-editor-inspection-1", string.Join("\n", described));
        }

        [Test]
        public void SubsystemAdaptersReportBoundedReadOnlyInventoryAndExtensions()
        {
            var root = new GameObject("SubsystemAuditRoot");
            var child = new GameObject("SubsystemAuditChild");
            child.transform.SetParent(root.transform, false);
            var rb = child.AddComponent<Rigidbody>();
            var cc = child.AddComponent<CharacterController>();
            var anim = child.AddComponent<Animator>();
            var agent = child.AddComponent<UnityEngine.AI.NavMeshAgent>();
            var audio = child.AddComponent<AudioSource>();
            var canvasGo = new GameObject("SubsystemAuditCanvas");
            canvasGo.AddComponent<Canvas>();
            TutorInspection.RegisterAdapter("AuditAdapter", () => new[] {"value=42"});
            try
            {
                var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v166-subsystems", action = "inspect.subsystems"});
                Assert.AreEqual("OK", response.status, response.detail);
                var report = response.inspection.subsystems;
                Assert.IsNotNull(report);
                Assert.AreEqual("tutor-subsystems-1", report.schema);
                Assert.IsTrue(report.readOnly && report.bounded);
                Assert.GreaterOrEqual(report.adapters.Length, 10);
                Assert.LessOrEqual(report.adapters.Length, TutorSubsystemInspection.MaxAdapters);
                foreach(var name in new[] {"InputSystem", "Cinemachine", "Animator", "NavMesh", "PhysicsCharacter", "UI", "Audio", "Terrain", "SceneFusion", "Extensions"})
                    Assert.IsTrue(report.adapters.Any(a => a.name == name), "Missing subsystem adapter " + name);
                foreach(var adapter in report.adapters)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(adapter.status), adapter.name);
                    Assert.LessOrEqual(adapter.details.Length, TutorSubsystemInspection.MaxDetails, adapter.name);
                }
                var physics = report.adapters.First(a => a.name == "PhysicsCharacter");
                Assert.GreaterOrEqual(physics.objectCount, 2);
                StringAssert.Contains("rigidbody=SubsystemAuditChild", string.Join("\n", physics.details));
                StringAssert.Contains("character=SubsystemAuditChild", string.Join("\n", physics.details));
                var animator = report.adapters.First(a => a.name == "Animator");
                StringAssert.Contains("object=SubsystemAuditChild", string.Join("\n", animator.details));
                var nav = report.adapters.First(a => a.name == "NavMesh");
                StringAssert.Contains("agent=SubsystemAuditChild", string.Join("\n", nav.details));
                var audioAdapter = report.adapters.First(a => a.name == "Audio");
                StringAssert.Contains("sources=1", audioAdapter.summary);
                var ui = report.adapters.First(a => a.name == "UI");
                StringAssert.Contains("canvases=1", ui.summary);
                var extensions = report.adapters.First(a => a.name == "Extensions");
                Assert.AreEqual(1, extensions.objectCount);
                StringAssert.Contains("AuditAdapter", string.Join("\n", extensions.details));
                string text = string.Join("\n", response.inspection.items);
                StringAssert.Contains("subsystems.PhysicsCharacter=observed", text);
                StringAssert.Contains("subsystems.InputSystem=", text);
                StringAssert.Contains("subsystems.Extensions=observed;objects=1", text);
                Assert.IsTrue(response.inspection.evidence.Any(e => e.category == "subsystems" && e.subject == "PhysicsCharacter"));
                Assert.IsTrue(response.inspection.evidence.Any(e => e.category == "subsystems" && e.subject == "InputSystem"));
                Assert.LessOrEqual(response.inspection.items.Length, TutorInspection.MaxItems);
            }
            finally
            {
                TutorInspection.UnregisterAdapter("AuditAdapter");
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }
        }

}