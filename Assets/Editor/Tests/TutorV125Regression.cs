using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV125Regression
    {
        [Test]
        public void CompatibilityCaptureReportsVerifiedBoundsOptionalDegradationAndPortablePaths()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "TutorCompatibility שלום " + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tempDir);
            try
            {
                var report = TutorCompatibility.Capture(tempDir);
                Assert.AreEqual("tutor-compatibility-1", report.schema);
                Assert.IsTrue(report.readOnly && report.bounded && report.optionalIsolation && report.degradationSafe);
                Assert.IsNotNull(report.items);
                Assert.IsNotNull(report.limitations);
                Assert.AreEqual(TutorCompatibility.VerifiedUnity, report.verifiedUnity);
                Assert.AreEqual(TutorCompatibility.PackageUnity, report.declaredUnity);
                Assert.AreEqual("verified", report.unityCompatibility);
                Assert.AreEqual("verified", report.platformCompatibility);
                Assert.AreEqual("WindowsEditor", report.platformCompatibility == "verified" ? report.platform : "unexpected");
                CollectionAssert.Contains(report.verifiedPlatforms, "WindowsEditor");
                Assert.IsTrue(report.matrix.Any(r => r.dimension == "unity-editor" && r.status == "verified"));
                Assert.IsTrue(report.matrix.Any(r => r.dimension == "operating-system"));
                Assert.IsTrue(report.matrix.Any(r => r.dimension == "optional-isolation"));
                Assert.IsTrue(report.matrix.Any(r => r.dimension == "runtime-paths"));
                Assert.GreaterOrEqual(report.capabilities.Length, 10);
                Assert.LessOrEqual(report.capabilities.Length, TutorCompatibility.MaxCapabilities);
                foreach(var capability in report.capabilities)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(capability.id));
                    Assert.IsFalse(string.IsNullOrEmpty(capability.status));
                    Assert.IsFalse(string.IsNullOrEmpty(capability.detail));
                    Assert.IsFalse(string.IsNullOrEmpty(capability.fallback));
                }
                Assert.IsTrue(report.capabilities.Any(c => c.id == "mcp-adapter" && c.available));
                Assert.IsTrue(report.capabilities.Any(c => c.id == "code-analysis" && c.available));
                Assert.IsTrue(report.degradationPlan.Length > 0);
                Assert.LessOrEqual(report.paths.Length, TutorCompatibility.MaxPaths);
                var runtimePath = report.paths.FirstOrDefault(p => p.kind == "runtime-storage");
                Assert.IsNotNull(runtimePath);
                Assert.IsTrue(runtimePath.exists && runtimePath.valid && runtimePath.spaces && runtimePath.unicode, JsonUtility.ToJson(runtimePath));
                Assert.IsTrue(runtimePath.normalized.Contains("TutorCompatibility שלום"));
                Assert.GreaterOrEqual(report.errorManifest.Length, 10);
                Assert.LessOrEqual(report.errorManifest.Length, TutorCompatibility.MaxErrors);
                var error = TutorCompatibility.FindError("PATH_NOT_PORTABLE");
                Assert.IsNotNull(error);
                Assert.IsFalse(string.IsNullOrEmpty(error.meaning));
                Assert.IsFalse(string.IsNullOrEmpty(error.recovery));
                Assert.IsTrue(error.retryable);
                Assert.IsNull(TutorCompatibility.FindError("NOT_A_REAL_CODE"));
                Assert.IsFalse(TutorCompatibility.FindError(null) != null);
                Assert.LessOrEqual(report.items.Length, TutorCompatibility.MaxItems);
                Assert.IsTrue(report.items.Any(i => i.StartsWith("compatibility.schema=tutor-compatibility-1")));
                Assert.IsTrue(report.items.Any(i => i.Contains("compatibility.optionalIsolation=true")));
                Assert.IsTrue(report.items.Any(i => i.StartsWith("compatibility.errors.count=") && i.Contains("PATH_NOT_PORTABLE")));
                Assert.IsTrue(report.limitations.Any(l => l.Contains("Optional subsystem")));
                Assert.IsTrue(report.limitations.Any(l => l.Contains("read-only")));
                string json = JsonUtility.ToJson(report);
                Assert.IsFalse(json.Contains("trustKey"));
                var trust = TutorAutomation.LoadTrust();
                if(trust != null && !string.IsNullOrEmpty(trust.trustKey)) Assert.IsFalse(json.Contains(trust.trustKey));
            }
            finally
            {
                if(Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void CompatibilityClassificationPortablePathsAndBridgeInspectAreReadOnly()
        {
            Assert.AreEqual("verified", TutorCompatibility.UnityCompatibilityStatus("6000.3.28f1"));
            Assert.AreEqual("compatible-unverified", TutorCompatibility.UnityCompatibilityStatus("6000.3.1f1"));
            Assert.AreEqual("outside-declared-range", TutorCompatibility.UnityCompatibilityStatus("2022.3.20f1"));
            Assert.AreEqual("outside-declared-range", TutorCompatibility.UnityCompatibilityStatus(""));
            Assert.AreEqual("6000.3", TutorCompatibility.MajorMinor("6000.3.28f1"));
            Assert.AreEqual("unknown", TutorCompatibility.MajorMinor("bad"));
            Assert.AreEqual("verified", TutorCompatibility.PlatformCompatibilityStatus("WindowsEditor"));
            Assert.AreEqual("unverified", TutorCompatibility.PlatformCompatibilityStatus("OSXEditor"));
            Assert.AreEqual("unverified", TutorCompatibility.PlatformCompatibilityStatus("LinuxEditor"));
            Assert.AreEqual("supported-built-in", TutorCompatibility.PipelineCompatibilityStatus("built-in"));
            Assert.AreEqual("supported-urp-observed", TutorCompatibility.PipelineCompatibilityStatus("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset"));
            Assert.AreEqual("supported-hdrp-unverified", TutorCompatibility.PipelineCompatibilityStatus("UnityEngine.Rendering.HighDefinition.HDRenderPipelineAsset"));
            Assert.AreEqual("custom-pipeline-unverified", TutorCompatibility.PipelineCompatibilityStatus("Custom.PipelineAsset"));
            Assert.AreEqual("a/b/c", TutorCompatibility.NormalizeRelative("./a\\b//c"));

            Assert.IsTrue(TutorCompatibility.IsPortablePath("C:/Temp/Portable שלום/cache", out string normalized, out bool spaces, out bool unicode, out bool tooLong));
            Assert.IsTrue(spaces && unicode && !tooLong);
            Assert.AreEqual("C:/Temp/Portable שלום/cache", normalized);
            Assert.IsFalse(TutorCompatibility.IsPortablePath("C:/Temp/../escape", out _, out _, out _, out _));
            Assert.IsFalse(TutorCompatibility.IsPortablePath("C:/bad\u0001path", out _, out _, out _, out _));
            Assert.IsFalse(TutorCompatibility.IsPortablePath("   ", out _, out _, out _, out _));
            Assert.IsFalse(TutorCompatibility.IsPortablePath(new string('a', 260), out _, out _, out _, out _));

            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool dirtyBefore = scene.isDirty;
            int objectsBefore = scene.rootCount;
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v125-compat", action = "compatibility.report", runtimePath = "C:/Temp/Bad/../Escape"});
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsTrue(LocalBridge.IsReadOnly("compatibility.report"));
            Assert.IsNotNull(response.compatibility);
            Assert.AreEqual("tutor-compatibility-1", response.compatibility.schema);
            Assert.AreEqual(TutorCompatibility.VerifiedUnity, response.compatibility.verifiedUnity);
            Assert.IsTrue(response.compatibility.readOnly && response.compatibility.optionalIsolation && response.compatibility.degradationSafe);
            Assert.IsTrue(response.compatibility.paths.Any(p => p.kind == "runtime-storage" && !p.valid));
            Assert.IsTrue(response.items.Any(i => i.StartsWith("compatibility.schema=")));
            Assert.IsNotNull(response.evidence);
            Assert.AreEqual(TutorEvidence.Schema, response.evidence.schema);
            Assert.IsTrue(response.inspection != null || response.evidence != null);
            Assert.AreEqual(dirtyBefore, scene.isDirty);
            Assert.AreEqual(objectsBefore, scene.rootCount);
            var expected = TutorCompatibility.Capture("C:/Temp/Bad/../Escape");
            Assert.AreEqual(expected.overall, response.compatibility.overall);
            Assert.AreEqual(expected.platformCompatibility, response.compatibility.platformCompatibility);
            Assert.IsFalse(JsonUtility.ToJson(response.compatibility).Contains("trustKey"));
            var trust = TutorAutomation.LoadTrust();
            if(trust != null && !string.IsNullOrEmpty(trust.trustKey)) Assert.IsFalse(JsonUtility.ToJson(response.compatibility).Contains(trust.trustKey));
        }
    }
}
