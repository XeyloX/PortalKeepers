using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV132Regression
    {
        [Test]
        public void DurableAttemptLedgerRecordsIsolatesMistakesAndRejectsUnsafeInput()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = Path.Combine(Path.GetTempPath(), "tutor-attempts-" + Guid.NewGuid().ToString("N") + ".json");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                var empty = TutorAttemptLedger.Capture("learner-a");
                Assert.AreEqual("tutor-attempt-history-1", empty.schema);
                Assert.IsTrue(empty.readOnly && empty.bounded && !empty.progressMutation);
                Assert.AreEqual(0, empty.total);
                var first = TutorAttemptLedger.Record("learner-a", "first-object", 0, "practice", "failed", "Initial movement attempt failed.", true);
                Assert.AreEqual(32, first.id.Length);
                TutorAttemptLedger.Record("learner-a", "first-object", 0, "practice", "passed", "Retried successfully.", true);
                TutorAttemptLedger.Record("learner-a", "movement", 1, "diagnostic", "failed", "Jump timing mismatch.", false);
                TutorAttemptLedger.Record("learner-b", "first-object", 0, "practice", "failed", "Other learner failure.", false);
                var report = TutorAttemptLedger.Capture("learner-a");
                Assert.AreEqual(3, report.total);
                Assert.AreEqual(1, report.passed);
                Assert.AreEqual(2, report.failed);
                Assert.AreEqual(2, report.mistakeCount);
                Assert.AreEqual(3, report.returned);
                Assert.IsTrue(report.recent.All(a => a.learner == "learner-a"));
                Assert.IsTrue(report.mistakes.Any(m => m.lesson == "first-object" && m.kind == "practice" && m.count == 1));
                Assert.IsTrue(report.mistakes.Any(m => m.lesson == "movement" && m.kind == "diagnostic" && m.count == 1));
                var other = TutorAttemptLedger.Capture("learner-b");
                Assert.AreEqual(1, other.total);
                Assert.AreEqual(0, TutorAttemptLedger.Capture("learner-c").total);
                string json = JsonUtility.ToJson(report) + string.Join("\n", report.items);
                Assert.IsFalse(json.Contains("Other learner failure"));
                Assert.IsFalse(json.Contains("trustKey"));
                Assert.IsFalse(json.Contains(Path.GetTempPath()));
                var trust = TutorAutomation.LoadTrust();
                if(trust != null && !string.IsNullOrEmpty(trust.trustKey)) Assert.IsFalse(json.Contains(trust.trustKey));

                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.Record("bad learner!", "first-object", 0, "practice", "passed", "", false));
                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.Record("learner-a", "first-object", -1, "practice", "passed", "", false));
                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.Record("learner-a", "first-object", 0, "unknown", "passed", "", false));
                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.Record("learner-a", "first-object", 0, "practice", "unknown", "", false));
                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.Record("learner-a", "first-object", 0, "practice", "passed", "has\ncontrol", false));
                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.Record("learner-a", "first-object", 0, "practice", "passed", "api" + "key=ABCDEF0123456789", false));
                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.Capture("bad id!"));
            }
            finally
            {
                TutorAttemptLedger.StorePathOverride = oldPath;
                foreach(var suffix in new[] {"", ".previous", ".tmp"}) try { if(File.Exists(temp + suffix)) File.Delete(temp + suffix); } catch { }
            }
        }

        [Test]
        public void AttemptBridgeInspectionIsReadOnlyBoundedAndRedacted()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = Path.Combine(Path.GetTempPath(), "tutor-attempt-inspect-" + Guid.NewGuid().ToString("N") + ".json");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                TutorAttemptLedger.Record("learner-inspect", "first-object", 0, "explanation", "failed", "Needs clearer explanation.", true);
                Assert.IsTrue(LocalBridge.IsReadOnly("attempt.list"));
                Assert.IsTrue(LocalBridge.IsRoutine("attempt.record"));
                CollectionAssert.Contains(LocalBridge.CapabilityList(), "attempt.list");
                bool dirty = UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty;
                int roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().rootCount;
                var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v132-attempt", action = "attempt.list", student = "learner-inspect"});
                Assert.AreEqual("OK", response.status, response.detail);
                Assert.IsNotNull(response.attempts);
                Assert.AreEqual("tutor-attempt-history-1", response.attempts.schema);
                Assert.AreEqual("learner-inspect", response.attempts.learner);
                Assert.AreEqual(1, response.attempts.total);
                Assert.IsTrue(response.items.Any(i => i.StartsWith("attempts.schema=")));
                Assert.IsNotNull(response.evidence);
                Assert.AreEqual(TutorEvidence.Schema, response.evidence.schema);
                Assert.AreEqual(dirty, UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty);
                Assert.AreEqual(roots, UnityEngine.SceneManagement.SceneManager.GetActiveScene().rootCount);
                string text = JsonUtility.ToJson(response);
                Assert.IsFalse(text.Contains("trustKey"));
                var trust = TutorAutomation.LoadTrust();
                if(trust != null && !string.IsNullOrEmpty(trust.trustKey)) Assert.IsFalse(text.Contains(trust.trustKey));
            }
            finally
            {
                TutorAttemptLedger.StorePathOverride = oldPath;
                foreach(var suffix in new[] {"", ".previous", ".tmp"}) try { if(File.Exists(temp + suffix)) File.Delete(temp + suffix); } catch { }
            }
        }
    }
}
