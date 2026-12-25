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
}
