using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV123Regression
    {
        private static string TempStore() => Path.Combine(Path.GetTempPath(), "tutor123-mastery-" + Guid.NewGuid().ToString("N") + ".json");
        private static void Cleanup(string path)
        {
            foreach(var suffix in new[] {"", ".tmp", ".previous"})
                try { if(File.Exists(path + suffix)) File.Delete(path + suffix); } catch { }
        }
        private static TutorMasteryAssessment.ConceptView Concept(TutorMasteryAssessment.Report report, string id) =>
            report.concepts.FirstOrDefault(c => string.Equals(c.concept, id, StringComparison.OrdinalIgnoreCase));

        [Test]
        public void MasteryDistinguishesImplementationAssistedUnderstandingRetentionAndPrerequisites()
        {
            string oldPath = TutorMasteryAssessment.StorePathOverride;
            string file = TempStore();
            TutorMasteryAssessment.StorePathOverride = file;
            try
            {
                var empty = TutorMasteryAssessment.Capture("student-a");
                Assert.AreEqual("tutor-mastery-assessment-1", empty.schema);
                Assert.IsTrue(empty.readOnly && empty.bounded);
                Assert.AreEqual("student-a", empty.student);
                Assert.AreEqual(0, empty.evidenceCount);
                Assert.AreEqual("unproven", Concept(empty, "movement").mastery);
                Assert.IsFalse(Concept(empty, "movement").independentMastery);

                TutorMasteryAssessment.RecordEvidence("student-a", "movement", "implementation-check", "movement", "runtime", "Passed movement check.", false, false, 95, 4);
                TutorMasteryAssessment.RecordEvidence("student-a", "movement", "completion", "movement", "lesson", "Completed lesson.", false, false, 100, 1);
                TutorMasteryAssessment.RecordEvidence("student-a", "movement", "ai-assisted-practice", "movement", "assistant", "Assisted practice only.", false, true, 100, 1);
                var implemented = TutorMasteryAssessment.Capture("student-a");
                var movement = Concept(implemented, "movement");
                Assert.AreEqual("implemented-unverified", movement.mastery);
                Assert.IsFalse(movement.independentMastery, "Checks, completion and AI-assisted practice alone cannot prove mastery.");
                Assert.AreEqual(3, movement.evidenceCount);
                Assert.AreEqual(1, movement.aiAssistedCount);
                Assert.AreEqual(0, movement.independentCount);
                Assert.AreEqual(0, implemented.masteredCount);

                TutorMasteryAssessment.RecordEvidence("student-a", "movement", "explanation", "movement", "learner", "Explained acceleration independently.", true, false, 85, 3);
                var explained = Concept(TutorMasteryAssessment.Capture("student-a"), "movement");
                Assert.AreEqual("practicing", explained.mastery);
                Assert.IsFalse(explained.independentMastery, "Understanding without independent application is not retained mastery.");
                Assert.AreEqual(1, explained.independentCount);

                TutorMasteryAssessment.RecordEvidence("student-a", "movement", "independent-application", "movement", "runtime", "Applied acceleration in a new setup.", true, false, 80, 5);
                var retainedReport = TutorMasteryAssessment.Capture("student-a");
                var retained = Concept(retainedReport, "movement");
                Assert.AreEqual("retained", retained.mastery);
                Assert.IsTrue(retained.independentMastery);
                Assert.AreEqual(2, retained.independentCount);
                Assert.GreaterOrEqual(retained.retentionScore, 65f);
                Assert.IsTrue(retained.recommendations.Any(r => r.Contains("periodic retention")), string.Join(" | ", retained.recommendations));
                Assert.AreEqual(1, retainedReport.masteredCount);

                TutorMasteryAssessment.RecordEvidence("student-a", "jump", "explanation", "jump", "learner", "Low score explanation.", true, false, 30, 4);
                TutorMasteryAssessment.RecordEvidence("student-a", "jump", "independent-application", "jump", "runtime", "Low score application.", true, false, 30, 4);
                var low = Concept(TutorMasteryAssessment.Capture("student-a"), "jump");
                Assert.AreEqual("practicing", low.mastery);
                Assert.IsFalse(low.independentMastery);
                Assert.Less(low.retentionScore, 65f);

                TutorMasteryAssessment.RecordEvidence("student-a", "camera-control", "explanation", "camera-control", "learner", "Explained orbit camera independently.", true, false, 90, 3);
                TutorMasteryAssessment.RecordEvidence("student-a", "camera-control", "independent-application", "camera-control", "runtime", "Applied orbit and clamp independently.", true, false, 88, 4);
                var camera = Concept(TutorMasteryAssessment.Capture("student-a"), "camera-control");
                Assert.IsTrue(camera.independentMastery);
                Assert.IsFalse(camera.prerequisiteSatisfied, "input-actions prerequisite evidence is missing.");
                Assert.IsTrue(camera.recommendations.Any(r => r.Contains("prerequisite")), string.Join(" | ", camera.recommendations));

                TutorMasteryAssessment.RecordEvidence("student-a", "input-actions", "explanation", "input-actions", "learner", "Explained action maps.", true, false, 90, 3);
                TutorMasteryAssessment.RecordEvidence("student-a", "input-actions", "independent-application", "input-actions", "runtime", "Applied actions independently.", true, false, 88, 4);
                camera = Concept(TutorMasteryAssessment.Capture("student-a"), "camera-control");
                Assert.IsTrue(camera.prerequisiteSatisfied);

                TutorMasteryAssessment.RecordEvidence("student-b", "movement", "explanation", "movement", "learner", "Other learner explanation.", true, false, 80, 3);
                var onlyA = TutorMasteryAssessment.Capture("student-a");
                var onlyB = TutorMasteryAssessment.Capture("student-b");
                var all = TutorMasteryAssessment.Capture("");
                Assert.IsTrue(onlyA.concepts.Any(c => c.concept == "movement" && c.independentMastery));
                Assert.AreEqual("practicing", Concept(onlyB, "movement").mastery);
                Assert.AreEqual(onlyA.evidenceCount + onlyB.evidenceCount, all.evidenceCount);
                Assert.GreaterOrEqual(all.conceptCount, 8);

                var exported = TutorMasteryAssessment.Export("student-a");
                Assert.AreEqual("tutor-mastery-evidence-1", exported.schema);
                Assert.IsTrue(exported.evidence.All(e => e.student == "student-a"));
                string json = TutorMasteryAssessment.ExportJson("student-a");
                Assert.IsTrue(json.Contains("tutor-mastery-evidence-1"));
                Assert.IsFalse(json.Contains("Other learner explanation"));

                var oldTime = DateTime.UtcNow.AddDays(-100).ToString("O");
                var dueBundle = new TutorMasteryAssessment.Bundle {
                    version = LocalBridge.Version, student = "student-due", exportedUtc = DateTime.UtcNow.ToString("O"),
                    evidence = new[] {
                        new TutorMasteryAssessment.Evidence {id = "due-1", student = "student-due", concept = "transfer-skill", kind = "explanation",
                            lesson = "transfer", source = "learner", note = "Old independent explanation.", timestampUtc = oldTime,
                            independent = true, score = 90, weight = 4},
                        new TutorMasteryAssessment.Evidence {id = "due-2", student = "student-due", concept = "transfer-skill", kind = "independent-application",
                            lesson = "transfer", source = "runtime", note = "Old independent application.", timestampUtc = oldTime,
                            independent = true, score = 88, weight = 4}
                    }
                };
                var dueReport = TutorMasteryAssessment.ImportJson(JsonUtility.ToJson(dueBundle), false);
                var due = Concept(dueReport, "transfer-skill");
                Assert.AreEqual("needs-review", due.mastery);
                Assert.IsTrue(due.dueForReview);
                Assert.IsFalse(due.independentMastery);
                Assert.GreaterOrEqual(dueReport.dueCount, 1);
                Assert.IsTrue(due.recommendations.Any(r => r.Contains("review")), string.Join(" | ", due.recommendations));

                // Bundle import is explicit, merge-safe and preserves unrelated students.
                var bBefore = TutorMasteryAssessment.Capture("student-b").evidenceCount;
                var mergeResult = TutorMasteryAssessment.ImportJson(JsonUtility.ToJson(exported), true);
                Assert.GreaterOrEqual(mergeResult.evidenceCount, exported.evidence.Length);
                Assert.AreEqual(bBefore, TutorMasteryAssessment.Capture("student-b").evidenceCount);

                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("student-a", "movement", "explanation", "movement", "x", "both", true, true, 50, 1));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("student-a", "movement", "ai-assisted-practice", "movement", "x", "assisted", true, true, 50, 1));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("student-a", "movement", "independent-application", "movement", "x", "not independent", false, false, 50, 1));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("student-a", "movement", "explanation", "movement", "x", "bad score", true, false, 101, 1));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("student-a", "movement", "explanation", "movement", "x", "bad weight", true, false, 80, 0));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("bad student!", "movement", "explanation", "movement", "x", "ok", true, false, 80, 1));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("student-a", "movement", "explanation", "movement", "x", "api" + "key=abc", true, false, 80, 1));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.RecordEvidence("student-a", "movement", "explanation", "movement", "x", "line\nbreak", true, false, 80, 1));

                var foreign = new TutorMasteryAssessment.Bundle {version = "test", student = "student-other", exportedUtc = DateTime.UtcNow.ToString("O"),
                    evidence = new[] {new TutorMasteryAssessment.Evidence {id = "foreign-1", student = "student-due", concept = "movement", kind = "explanation",
                        lesson = "movement", source = "learner", note = "Mismatched owner.", timestampUtc = DateTime.UtcNow.ToString("O"), independent = true, score = 80, weight = 1}}};
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.ImportJson(JsonUtility.ToJson(foreign), true));
                var malformed = new TutorMasteryAssessment.Bundle {version = "test", student = "student-x", exportedUtc = DateTime.UtcNow.ToString("O"),
                    evidence = new[] {new TutorMasteryAssessment.Evidence {id = "bad-1", student = "student-x", concept = "movement", kind = "ai-assisted-practice",
                        lesson = "movement", source = "assistant", note = "bad", timestampUtc = DateTime.UtcNow.ToString("O"), independent = true, score = 80, weight = 1}}};
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.ImportJson(JsonUtility.ToJson(malformed), true));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.ImportJson(new string('x', 524289), true));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.ExportJson("bad id!"));

                string reportJson = JsonUtility.ToJson(TutorMasteryAssessment.Capture(""));
                Assert.IsFalse(reportJson.Contains("tutor123-mastery-"));
                var trust = TutorAutomation.LoadTrust();
                if(trust != null && !string.IsNullOrEmpty(trust.trustKey))
                    Assert.IsFalse(reportJson.Contains(trust.trustKey), "Mastery report must never expose trust keys.");

                Assert.IsTrue(LocalBridge.IsReadOnly("mastery.assessment"));
                Assert.IsTrue(LocalBridge.IsReadOnly("mastery.export"));
                Assert.IsTrue(LocalBridge.IsRoutine("mastery.evidence.add"));
                Assert.IsTrue(LocalBridge.IsRoutine("mastery.evidence.import"));
                TutorMasteryAssessment.RecordEvidence("default", "movement", "explanation", "movement", "learner", "Bound profile explanation.", true, false, 85, 3);
                var inspectAssessment = LocalBridge.Inspect(new LocalBridge.Request {id = "v123-assess", action = "mastery.assessment"});
                Assert.AreEqual("OK", inspectAssessment.status, inspectAssessment.detail);
                Assert.IsNotNull(inspectAssessment.mastery);
                Assert.AreEqual("tutor-mastery-assessment-1", inspectAssessment.mastery.schema);
                Assert.IsTrue(inspectAssessment.mastery.readOnly && inspectAssessment.mastery.bounded);
                Assert.AreEqual("default", inspectAssessment.mastery.student);
                Assert.GreaterOrEqual(inspectAssessment.mastery.conceptCount, 2);
                Assert.IsTrue(inspectAssessment.items.Any(i => i.StartsWith("mastery.schema=", StringComparison.Ordinal)));
                Assert.IsNotNull(inspectAssessment.evidence);
                Assert.AreEqual(TutorEvidence.Schema, inspectAssessment.evidence.schema);
                Assert.IsFalse(JsonUtility.ToJson(inspectAssessment).Contains("api" + "key=abc"));
                Assert.Throws<UnauthorizedAccessException>(() => LocalBridge.Inspect(new LocalBridge.Request {id = "v123-other", action = "mastery.assessment", student = "student-a"}));
                var inspectExport = LocalBridge.Inspect(new LocalBridge.Request {id = "v123-export", action = "mastery.export"});
                Assert.AreEqual("OK", inspectExport.status, inspectExport.detail);
                Assert.IsTrue(inspectExport.masteryExport.Contains("tutor-mastery-evidence-1"));
                Assert.IsTrue(inspectExport.masteryExport.Contains("default"));
                Assert.IsFalse(inspectExport.masteryExport.Contains("student-b"));
            }
            finally
            {
                TutorMasteryAssessment.StorePathOverride = oldPath;
                Cleanup(file);
            }
        }
    }
}
