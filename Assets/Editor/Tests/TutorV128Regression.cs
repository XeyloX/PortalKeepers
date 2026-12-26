using System.Linq;
using NUnit.Framework;
using UnityEngine;
namespace TutorStudy.Tests
{
    public sealed class TutorV128Regression
    {
        [Test]
        public void DistributionReportIsReadOnlyBoundedAndPrivateReleaseSafe()
        {
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v128-dist", action = "distribution.status"});
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsNotNull(response.distribution);
            var r = response.distribution;
            Assert.AreEqual(TutorDistribution.Schema, r.schema);
            Assert.AreEqual(LocalBridge.Version, r.version);
            Assert.IsTrue(r.readOnly && r.bounded && r.privateDevelopment);
            Assert.IsFalse(r.publicRegistryPublished);
            Assert.IsFalse(r.publicReady);
            Assert.AreEqual("com.tutorstudy.editor", r.packageName);
            if(r.packageOnly) { Assert.IsTrue(r.readmePresent, "source=" + r.packageSource + " entries=" + string.Join(",", r.topLevelEntries)); Assert.IsTrue(r.toolsPresent && r.nodeAdapterPresent, "tools missing entries=" + string.Join(",", r.topLevelEntries)); }
            Assert.GreaterOrEqual(r.checkCount, 9);
            Assert.AreEqual(r.checkCount, r.passedCheckCount + r.failedCheckCount);
            Assert.IsTrue(r.checks.Any(c => c.id == "license-inventory" && !c.ok && c.detail.Contains("LICENSE")));
            Assert.IsTrue(r.checks.Any(c => c.id == "external-acceptance" && !c.ok));
            Assert.IsTrue(r.checks.Any(c => c.id == "deterministic-packaging" && c.ok));
            Assert.GreaterOrEqual(r.guidance.Length, 5);
            StringAssert.Contains("public release blocked", string.Join(" ", r.guidance));
            Assert.LessOrEqual(r.limitations.Length, 8);
            Assert.GreaterOrEqual(r.topLevelEntryCount, 0);
            Assert.LessOrEqual(r.topLevelEntryCount, TutorDistribution.MaxEntries);
            if(r.packageOnly) Assert.Greater(r.topLevelEntryCount, 0);
            Assert.LessOrEqual(r.items.Length, TutorDistribution.MaxItems);
            StringAssert.Contains("distribution.overall=", string.Join("\n", r.items));
            Assert.IsTrue(r.internalCheckCount > 0 && r.internalPassedCount <= r.internalCheckCount);
            Assert.IsTrue(r.externalBlockerCount >= 1);
            Assert.IsTrue(r.internalReady == (r.internalCheckCount == r.internalPassedCount));
            if(!r.internalReady) Assert.AreEqual("internal-blockers", r.overall, "Internal failures must not be reported as private-ready-external-blockers.");
            else Assert.AreEqual("private-ready-external-blockers", r.overall);
            if(r.packageOnly)
            {
                Assert.IsTrue(r.packageOnly, "Installed package root must be package-only: " + string.Join(",", r.unexpectedEntries));
                Assert.IsTrue(r.privateFilesExcluded);
                Assert.IsTrue(r.checks.Any(c => c.id == "package-only-layout" && c.ok));
            }
            string json = JsonUtility.ToJson(r);
            Assert.IsFalse(json.Contains("trustKey"));
            Assert.IsFalse(json.Contains("password"));
            var trust = TutorAutomation.LoadTrust();
            if(trust != null) Assert.IsFalse(json.Contains(trust.trustKey));
        }
    }
}
