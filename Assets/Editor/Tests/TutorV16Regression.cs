using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TutorStudy;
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

}