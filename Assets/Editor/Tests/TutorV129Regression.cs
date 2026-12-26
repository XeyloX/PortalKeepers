using System.Linq;
using NUnit.Framework;
using UnityEngine;
namespace TutorStudy.Tests
{
    public sealed class TutorV129Regression
    {
        [Test]
        public void AcceptanceMatrixIsReadOnlyBoundedAndHonestAboutExternalBlockers()
        {
            Assert.IsTrue(LocalBridge.IsReadOnly("acceptance.matrix"));
            CollectionAssert.Contains(LocalBridge.CapabilityList(), "acceptance.matrix");
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v129-acceptance", action = "acceptance.matrix"});
            Assert.AreEqual("OK", response.status, response.detail);
            var a = response.acceptance;
            Assert.IsNotNull(a);
            Assert.AreEqual("tutor-acceptance-matrix-1", a.schema);
            Assert.AreEqual(LocalBridge.Version, a.version);
            Assert.IsTrue(a.readOnly && a.bounded && a.privateDevelopment && !a.publicReady && a.externalAcceptanceRequired);
            Assert.AreEqual(142, a.originalRequirementCount);
            Assert.AreEqual(132, a.verifiedCompleteCount);
            Assert.AreEqual(7, a.awaitingAcceptanceCount);
            Assert.AreEqual(0, a.partialOrNotStartedCount);
            Assert.AreEqual(3, a.externalBlockedCount);
            Assert.AreEqual(132 + 7 + 3, a.originalRequirementCount);
            Assert.AreEqual(18, a.expansionVerifiedLocalCount);
            Assert.AreEqual(9, a.benchmarkTargetCount);
            Assert.AreEqual(9, a.fixtureCategoryCount);
            Assert.AreEqual(9, a.fixtureCategories.Distinct().Count());
            Assert.AreEqual("local-verified-external-pending", a.overall);
            Assert.GreaterOrEqual(a.rowCount, 5); Assert.AreEqual(a.rowCount, a.rows.Length);
            Assert.GreaterOrEqual(a.blockerCount, 3); Assert.AreEqual(a.blockerCount, a.blockers.Length);
            Assert.GreaterOrEqual(a.harnessCount, 10); Assert.AreEqual(a.harnessCount, a.harnesses.Length);
            Assert.IsTrue(a.harnesses.Any(h => h.file.Contains("requirements-audit") && h.present));
            Assert.IsTrue(a.harnesses.Any(h => h.file.Contains("EditMode") && h.present));
            Assert.IsTrue(a.rows.Any(r => r.id == "public-release" && r.status == "blocked-external"));
            Assert.GreaterOrEqual(a.limitations.Length, 3);
            Assert.LessOrEqual(a.items.Length, TutorAcceptanceMatrix.MaxItems);
            Assert.IsTrue(response.items.Any(i => i.StartsWith("acceptance.schema=tutor-acceptance-matrix-1")));
            Assert.IsTrue(a.items.Any(i => i.StartsWith("acceptance.original=142;verified=132;awaiting=7;partialOrNotStarted=0;externalBlocked=3")));
            StringAssert.Contains("publicReady=false", string.Join("\n", response.items));
            Assert.IsNotNull(response.evidence);
            string text = JsonUtility.ToJson(response);
            Assert.IsFalse(text.Contains("trustKey"));
            var trust = TutorAutomation.LoadTrust();
            if(trust != null && !string.IsNullOrEmpty(trust.trustKey)) Assert.IsFalse(text.Contains(trust.trustKey));
        }
    }
}
