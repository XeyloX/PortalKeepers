using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV114Regression
    {
        [Test]
        public void ContextSnapshotIsBoundedPrivateRevisionedAndIncremental()
        {
            string dev = "v114-context-" + Guid.NewGuid().ToString("N");
            string oldTrust = TutorAutomation.TrustPathOverride;
            string trustFile = Path.Combine(Path.GetTempPath(), "tutor-v114-trust-" + Guid.NewGuid().ToString("N") + ".json");
            string trustKey = "";
            try
            {
                TutorAutomation.TrustPathOverride = trustFile;
                trustKey = TutorAutomation.EnableTrust(dev).trustKey;
                Lessons.UseDeveloper(dev);
                var request = new LocalBridge.Request {id = Guid.NewGuid().ToString("N"), action = "context.snapshot", clientId = dev, trustKey = trustKey};
                var response = LocalBridge.Inspect(request);
                Assert.AreEqual("OK", response.status, response.detail);
                Assert.IsNotNull(response.context);
                var c = response.context;
                Assert.AreEqual("tutor-context-1", c.schema);
                Assert.IsTrue(c.readOnly && c.bounded && c.fresh);
                Assert.AreEqual(30, c.ttlSeconds);
                Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(c.revision, "^[0-9a-f]{24}$"), c.revision);
                Assert.AreEqual(6, c.sections.Length);
                CollectionAssert.AreEquivalent(new[] {"environment", "project", "lesson", "issues", "verification", "preferences"},
                    c.sections.Select(s => s.name).ToArray());
                foreach (var section in c.sections)
                {
                    Assert.IsTrue(section.included);
                    Assert.IsTrue(section.changed);
                    Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(section.revision, "^[0-9a-f]{64}$"), section.name);
                    Assert.IsNotNull(section.facts);
                    Assert.LessOrEqual(section.facts.Length, TutorContext.MaxFactsPerSection);
                    foreach (var fact in section.facts) Assert.IsFalse(string.IsNullOrEmpty(fact), section.name);
                }
                string json = JsonUtility.ToJson(c);
                StringAssert.Contains("tutor-context-1", json);
                StringAssert.Contains("context.schema=tutor-context-1", string.Join("\n", c.items));
                Assert.IsFalse(json.Contains("trustKey"), "Context must not expose trust key fields");
                Assert.IsFalse(json.Contains(Application.dataPath), "Context must not expose absolute project paths");
                Assert.IsFalse(json.Contains("3D Object"), "Context must not reveal hidden hints");
                Assert.IsFalse(json.Contains("highlight"), "Context should not leak UI internals");
                StringAssert.Contains("hints.redacted=true", json);
                Assert.IsTrue(c.facts("lesson").Any(f => f.StartsWith("current.hintRevealed=", StringComparison.Ordinal)));

                var second = LocalBridge.Inspect(new LocalBridge.Request {id = Guid.NewGuid().ToString("N"), action = "context.snapshot",
                    sinceRevision = c.revision, clientId = dev, trustKey = trustKey});
                Assert.AreEqual("OK", second.status, second.detail);
                Assert.IsTrue(second.context.unchanged);
                Assert.AreEqual(0, second.context.changedSections.Length);
                Assert.IsTrue(second.context.sections.All(s => !s.included && !s.changed));
                Assert.AreEqual(c.revision, second.context.revision);

                var temp = new GameObject("V114ContextProbe");
                try
                {
                    var changed = LocalBridge.Inspect(new LocalBridge.Request {id = Guid.NewGuid().ToString("N"), action = "context.snapshot",
                        clientId = dev, trustKey = trustKey});
                    Assert.IsFalse(changed.context.unchanged);
                    Assert.AreNotEqual(c.revision, changed.context.revision);
                    Assert.IsTrue(changed.context.changedSections.Contains("project"));
                }
                finally { UnityEngine.Object.DestroyImmediate(temp); }
            }
            finally
            {
                Lessons.UseDeveloper("");
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldTrust;
                try { if(File.Exists(trustFile)) File.Delete(trustFile); } catch { }
                TutorAutomation.PublishDiscovery();
            }
        }
    }

    internal static class TutorContextTestExtensions
    {
        public static string[] facts(this TutorContext.Report report, string section) =>
            report.sections.First(s => s.name == section).facts;
    }
}
