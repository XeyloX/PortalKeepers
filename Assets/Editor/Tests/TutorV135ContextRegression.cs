using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV135ContextRegression
    {
        private static string NewTempPath(string label) =>
            Path.Combine(Path.GetTempPath(), "tutor-v135-" + label + "-" + Guid.NewGuid().ToString("N") + ".json");
        private static void DeleteSuffixes(string path)
        {
            foreach (string suffix in new[] {"", ".previous", ".tmp", ".corrupt"})
                try { if(File.Exists(path + suffix)) File.Delete(path + suffix); } catch { }
        }
        private static string CurrentLessonId()
        {
            var current = Lessons.Current();
            string line = current.items.FirstOrDefault(x => x.StartsWith("id=", StringComparison.Ordinal));
            if(line == null || line == "id=none")
            {
                Lessons.Select("first-object");
                current = Lessons.Current();
                line = current.items.First(x => x.StartsWith("id=", StringComparison.Ordinal));
            }
            return line.Substring(3);
        }

        [Test]
        public void ContextAttributesProvideFinerIncrementalInvalidationAndAttemptContinuity()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("context");
            string dev = "v135-context-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                Lessons.UseDeveloper(dev);
                string lesson = CurrentLessonId();
                string learner = "learner-a";
                var first = TutorContext.Capture(null, null, learner);
                Assert.AreEqual(6, first.sections.Length);
                foreach (var section in first.sections)
                {
                    Assert.IsNotNull(section.attributes);
                    Assert.IsTrue(section.attributes.Length > 0, section.name);
                    Assert.LessOrEqual(section.facts.Length, TutorContext.MaxFactsPerSection);
                    foreach (var attribute in section.attributes)
                    {
                        Assert.IsTrue(attribute.key.StartsWith(section.name + ".", StringComparison.Ordinal), attribute.key);
                        Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(attribute.revision, "^[0-9a-f]{16}$"), attribute.revision);
                        Assert.IsTrue(attribute.changed && attribute.included, attribute.key);
                    }
                }
                Assert.IsNotNull(first.attemptContinuity);
                Assert.AreEqual(0, first.attemptContinuity.total);
                Assert.AreEqual("fresh-start", first.attemptContinuity.resumeMode);
                Assert.IsFalse(first.stale || first.requiresFreshVerification);
                Assert.AreEqual("safe-resume", first.resumeMode);
                Assert.AreEqual(0, first.conflicts.Length);
                string firstJson = JsonUtility.ToJson(first);
                Assert.IsFalse(firstJson.Contains("trustKey"));
                Assert.IsFalse(firstJson.Contains(Application.dataPath));

                TutorAttemptLedger.Record(learner, lesson, 0, "practice", "failed", "PRIVATE_CONTEXT_NOTE", true);
                var second = TutorContext.Capture(first.revision, null, learner);
                Assert.IsFalse(second.unchanged);
                CollectionAssert.Contains(second.changedSections, "lesson");
                Assert.IsTrue(second.changedAttributes.Any(k => k.StartsWith("lesson.attempt.", StringComparison.Ordinal)));
                var lessonSection = second.sections.First(s => s.name == "lesson");
                Assert.IsTrue(lessonSection.changed && lessonSection.included);
                Assert.IsFalse(lessonSection.attributes.First(a => a.key == "lesson.current.step").changed);
                Assert.IsFalse(lessonSection.attributes.First(a => a.key == "lesson.current.step").included);
                Assert.IsTrue(lessonSection.attributes.First(a => a.key == "lesson.attempt.revision").changed);
                Assert.IsFalse(second.sections.First(s => s.name == "project").included);
                Assert.AreEqual(1, second.attemptContinuity.total);
                Assert.AreEqual("revisit-step", second.attemptContinuity.resumeMode);
                Assert.AreNotEqual(first.revision, second.revision);
                Assert.IsFalse(JsonUtility.ToJson(second).Contains("PRIVATE_CONTEXT_NOTE"));

                var unchanged = TutorContext.Capture(second.revision, null, learner);
                Assert.IsTrue(unchanged.unchanged);
                Assert.AreEqual(0, unchanged.changedSections.Length);
                Assert.AreEqual(0, unchanged.changedAttributes.Length);
                Assert.IsTrue(unchanged.sections.All(s => !s.changed && !s.included));
                Assert.IsTrue(unchanged.sections.SelectMany(s => s.attributes).All(a => !a.changed && !a.included));

                // Project hierarchy change invalidates only affected project attributes.
                var tempObject = new GameObject("V135ContextProbe");
                try
                {
                    var projectChanged = TutorContext.Capture(unchanged.revision, null, learner);
                    Assert.IsFalse(projectChanged.unchanged);
                    CollectionAssert.Contains(projectChanged.changedSections, "project");
                    Assert.IsTrue(projectChanged.changedAttributes.Contains("project.hierarchy.objects"));
                    Assert.IsFalse(projectChanged.changedAttributes.Contains("project.name"));
                    var projectSection = projectChanged.sections.First(s => s.name == "project");
                    Assert.IsTrue(projectSection.attributes.First(a => a.key == "project.hierarchy.objects").changed);
                    Assert.IsFalse(projectSection.attributes.First(a => a.key == "project.name").changed);
                }
                finally { UnityEngine.Object.DestroyImmediate(tempObject); }

                // Unknown sinceRevision returns a full, bounded snapshot.
                var unknown = TutorContext.Capture("000000000000000000000000", null, learner);
                Assert.IsFalse(unknown.unchanged);
                Assert.AreEqual(6, unknown.changedSections.Length);
                Assert.IsTrue(unknown.sections.All(s => s.changed && s.included));
            }
            finally
            {
                DeleteSuffixes(temp);
                TutorAttemptLedger.StorePathOverride = oldPath;
                Lessons.UseDeveloper("");
            }
        }

        [Test]
        public void ContextExpectationsDetectStaleAttributesAttemptsAndTtlWithSafeResumeGuidance()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("stale");
            string dev = "v135-stale-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                Lessons.UseDeveloper(dev);
                string lesson = CurrentLessonId();
                string learner = "learner-stale";
                var baseline = TutorContext.Capture(null, null, learner);
                var expectation = TutorContext.ExpectationFrom(baseline);

                var fresh = TutorContext.Capture(null, expectation, learner);
                Assert.IsFalse(fresh.stale || fresh.requiresFreshVerification);
                Assert.IsTrue(fresh.conflicts.Length == 0);
                Assert.AreEqual("safe-resume", fresh.resumeMode);
                Assert.IsTrue(fresh.resumeInstruction.Length > 0);

                TutorAttemptLedger.Record(learner, lesson, 0, "practice", "failed", "PRIVATE_STALE_NOTE", false);
                var stale = TutorContext.Capture(null, expectation, learner);
                Assert.IsTrue(stale.stale && stale.requiresFreshVerification);
                Assert.AreEqual("reverify-required", stale.resumeMode);
                Assert.IsTrue(stale.conflicts.Any(c => c.scope == "attempt"));
                Assert.IsTrue(stale.conflicts.Any(c => c.scope == "section" && c.key == "lesson"));
                StringAssert.Contains("Do not replay", stale.resumeInstruction);
                Assert.IsFalse(JsonUtility.ToJson(stale).Contains("PRIVATE_STALE_NOTE"));

                var expired = TutorContext.ExpectationFrom(baseline);
                expired.generatedUtc = DateTime.UtcNow.AddMinutes(-2).ToString("O");
                expired.maxAgeSeconds = 30;
                var ttl = TutorContext.Capture(null, expired, learner);
                Assert.IsTrue(ttl.stale && ttl.conflicts.Any(c => c.scope == "ttl"));

                var attribute = new ContextExpectation {
                    attributes = new[] {new KeyRevision {key = "project.name", revision = "not-current"}}
                };
                var attrResult = TutorContext.Capture(null, attribute, learner);
                Assert.IsTrue(attrResult.stale);
                Assert.IsTrue(attrResult.conflicts.Any(c => c.scope == "attribute" && c.key == "project.name"));
                CollectionAssert.Contains(attrResult.staleReasons, "attribute:project.name");
            }
            finally
            {
                DeleteSuffixes(temp);
                TutorAttemptLedger.StorePathOverride = oldPath;
                Lessons.UseDeveloper("");
            }
        }

        [Test]
        public void LessonAttemptContinuityIsBoundedIsolatedAndOmitsNotes()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("continuity");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                var empty = TutorAttemptLedger.GetLessonContinuity("learner-a", "first-object");
                Assert.AreEqual("tutor-attempt-continuity-1", empty.schema);
                Assert.IsFalse(empty.hasHistory);
                Assert.AreEqual("fresh-start", empty.resumeMode);
                Assert.IsTrue(empty.readOnly && empty.bounded && !empty.progressMutation);

                TutorAttemptLedger.Record("learner-a", "first-object", 0, "practice", "failed", "PRIVATE_CONT_A", true);
                TutorAttemptLedger.Record("learner-a", "first-object", 0, "practice", "passed", "PRIVATE_CONT_B", true);
                TutorAttemptLedger.Record("learner-a", "first-object", 1, "diagnostic", "blocked", "PRIVATE_CONT_C", false);
                TutorAttemptLedger.Record("learner-a", "movement", 0, "practice", "failed", "PRIVATE_CONT_D", false);
                TutorAttemptLedger.Record("learner-b", "first-object", 0, "practice", "failed", "PRIVATE_CONT_E", false);
                var continuity = TutorAttemptLedger.GetLessonContinuity("learner-a", "first-object");
                Assert.AreEqual(3, continuity.total);
                Assert.AreEqual(1, continuity.passed);
                Assert.AreEqual(1, continuity.failed);
                Assert.AreEqual(1, continuity.blocked);
                Assert.AreEqual(1, continuity.mistakes.Length);
                Assert.AreEqual("practice", continuity.mistakes[0].kind);
                Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(continuity.revision, "^[0-9a-f]{64}$"));
                Assert.AreEqual(continuity.revision, TutorAttemptLedger.GetLessonContinuity("learner-a", "first-object").revision);
                Assert.AreEqual(1, TutorAttemptLedger.GetLessonContinuity("learner-a", "movement").total);
                string json = JsonUtility.ToJson(continuity) + string.Join("\n", continuity.items);
                Assert.IsFalse(json.Contains("PRIVATE_CONT_"));
                Assert.IsFalse(json.Contains("learner-b"));
                Assert.Throws<ArgumentException>(() => TutorAttemptLedger.GetLessonContinuity("bad learner!", "first-object"));
            }
            finally
            {
                DeleteSuffixes(temp);
                TutorAttemptLedger.StorePathOverride = oldPath;
            }
        }

        [Test]
        public void AdaptiveTeachingIntegratesDurableContinuityReadOnlyWithoutDisclosingNotesOrHints()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("teaching");
            string dev = "v135-teaching-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                Lessons.UseDeveloper(dev);
                string packId = "v135-pack-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var pack = new Lessons.Pack {
                    id = packId, title = "V135 durable continuity fixture",
                    steps = new[] {
                        new Lessons.Step {text = "Explain the setup.", kind = "reviewCheckpoint", target = "", hint = "PRIVATE_V135_HINT"},
                        new Lessons.Step {text = "Apply the setup.", kind = "reviewCheckpoint", target = "", hint = "PRIVATE_V135_HINT_2"}
                    }
                };
                Lessons.SetTemporary(pack);
                TutorAttemptLedger.Record(dev, packId, 0, "practice", "failed", "PRIVATE_TEACHING_NOTE", true);
                int before = Lessons.ProgressFor(pack).index;
                var plan = TutorAdaptiveTeaching.Create(packId, 0, "practice", 2, true, new[] {"reported issue", "reported issue"});
                Assert.IsTrue(plan.readOnly && !plan.automaticProgressMutation && !plan.automaticAdvance);
                Assert.IsTrue(plan.attemptHistoryAvailable && plan.attemptContinuity != null);
                Assert.AreEqual(1, plan.attemptContinuity.total);
                Assert.AreEqual(2, plan.priorAttempts.Length, "Caller-reported history remains separate and unchanged.");
                Assert.AreEqual(1, plan.recurringMistakes.Length);
                Assert.AreEqual(1, plan.durableAttempts.Length);
                Assert.AreEqual(1, plan.durableMistakes.Length);
                Assert.AreEqual("foundational-guided-support", plan.adaptiveDifficulty);
                Assert.AreEqual("revisit-step", plan.attemptContinuity.resumeMode);
                Assert.IsTrue(plan.resumeGuidance.Length > 0);
                Assert.AreEqual(before, Lessons.ProgressFor(pack).index);
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("attempt.revision=", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("attempt.resume=", StringComparison.Ordinal)));
                string json = JsonUtility.ToJson(plan);
                Assert.IsFalse(json.Contains("PRIVATE_TEACHING_NOTE"));
                Assert.IsFalse(json.Contains("PRIVATE_V135_HINT"));
                Assert.IsFalse(json.Contains(Application.dataPath));
            }
            finally
            {
                Lessons.ClearTemporary();
                DeleteSuffixes(temp);
                TutorAttemptLedger.StorePathOverride = oldPath;
                Lessons.UseDeveloper("");
            }
        }

        [Test]
        public void ContextAndTeachingBridgeActionsExposeNewFieldsWithExistingSignatures()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("bridge");
            string oldTrust = TutorAutomation.TrustPathOverride;
            string trustFile = NewTempPath("trust");
            string dev = "v135-bridge-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                TutorAutomation.TrustPathOverride = trustFile;
                string trustKey = TutorAutomation.EnableTrust(dev).trustKey;
                Lessons.UseDeveloper(dev);
                string lesson = CurrentLessonId();
                TutorAttemptLedger.Record(dev, lesson, 0, "practice", "failed", "PRIVATE_BRIDGE_NOTE", true);

                var contextResponse = LocalBridge.Inspect(new LocalBridge.Request {
                    id = "v135-context", action = "context.snapshot", clientId = dev, trustKey = trustKey
                });
                Assert.AreEqual("OK", contextResponse.status, contextResponse.detail);
                Assert.IsNotNull(contextResponse.context);
                Assert.IsTrue(contextResponse.context.sections.All(s => s.attributes != null && s.attributes.Length > 0));
                Assert.IsNotNull(contextResponse.context.attemptContinuity);
                Assert.AreEqual(1, contextResponse.context.attemptContinuity.total);
                Assert.IsFalse(contextResponse.context.stale);
                Assert.IsTrue(contextResponse.items.Any(i => i.StartsWith("context.changedAttribute=", StringComparison.Ordinal)));
                string contextJson = JsonUtility.ToJson(contextResponse);
                Assert.IsFalse(contextJson.Contains("PRIVATE_BRIDGE_NOTE"));
                Assert.IsFalse(contextJson.Contains(trustKey));

                var teachingResponse = LocalBridge.Inspect(new LocalBridge.Request {
                    id = "v135-teaching", action = "teaching.plan", lesson = lesson, index = 0,
                    mode = "practice", assistanceLevel = 2, independent = true, history = new[] {"reported"},
                    clientId = dev, trustKey = trustKey
                });
                Assert.AreEqual("OK", teachingResponse.status, teachingResponse.detail);
                Assert.IsNotNull(teachingResponse.teaching);
                Assert.IsTrue(teachingResponse.teaching.attemptHistoryAvailable);
                Assert.AreEqual(1, teachingResponse.teaching.attemptContinuity.total);
                Assert.AreEqual(1, teachingResponse.teaching.priorAttempts.Length);
                Assert.IsFalse(JsonUtility.ToJson(teachingResponse).Contains("PRIVATE_BRIDGE_NOTE"));
            }
            finally
            {
                DeleteSuffixes(temp);
                DeleteSuffixes(trustFile);
                TutorAttemptLedger.StorePathOverride = oldPath;
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldTrust;
                Lessons.UseDeveloper("");
                try { TutorAutomation.PublishDiscovery(); } catch { }
            }
        }

        [Test]
        public void ContextBridgeForwardsStaleExpectationsTtlAndAttributesWithoutRawLearner()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("expect");
            string oldTrust = TutorAutomation.TrustPathOverride;
            string trustFile = NewTempPath("trust");
            string dev = "v135-expect-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                TutorAutomation.TrustPathOverride = trustFile;
                string trustKey = TutorAutomation.EnableTrust(dev).trustKey;
                Lessons.UseDeveloper(dev);
                string lesson = CurrentLessonId();
                TutorAttemptLedger.Record(dev, lesson, 0, "practice", "failed", "PRIVATE_EXPECT_NOTE", true);
                var first = LocalBridge.Inspect(new LocalBridge.Request {id = "v135-expect-first", action = "context.snapshot", clientId = dev, trustKey = trustKey});
                Assert.AreEqual("OK", first.status, first.detail);
                var baseline = first.context;
                var lessonSection = baseline.sections.First(s => s.name == "lesson");
                var projectSection = baseline.sections.First(s => s.name == "project");
                string attributeKey = lessonSection.attributes.First(a => a.key.Contains("hint")).key;
                string attributeRevision = lessonSection.attributes.First(a => a.key == attributeKey).revision;
                string now = DateTime.UtcNow.ToString("O");

                var current = LocalBridge.Inspect(new LocalBridge.Request {
                    id = "v135-expect-current", action = "context.snapshot", clientId = dev, trustKey = trustKey,
                    student = "untrusted-student-override",
                    expectedRevision = baseline.revision, expectedLessonRevision = lessonSection.revision,
                    expectedProjectRevision = projectSection.revision, expectedAttemptRevision = baseline.attemptContinuity.revision,
                    expectedAttributes = new[] {new KeyRevision {key = attributeKey, revision = attributeRevision}},
                    observedUtc = now, maxAgeSeconds = 30
                });
                Assert.AreEqual("OK", current.status, current.detail);
                Assert.IsFalse(current.context.stale, string.Join(",", current.context.conflicts.Select(c => c.scope + ":" + c.key)));
                Assert.IsFalse(current.context.requiresFreshVerification);
                Assert.AreEqual(0, current.context.conflicts.Length);
                Assert.AreEqual(baseline.attemptContinuity.total, current.context.attemptContinuity.total);
                Assert.IsFalse(JsonUtility.ToJson(current).Contains("PRIVATE_EXPECT_NOTE"));
                Assert.IsFalse(JsonUtility.ToJson(current).Contains(trustKey));

                var stale = LocalBridge.Inspect(new LocalBridge.Request {
                    id = "v135-expect-stale", action = "context.snapshot", clientId = dev, trustKey = trustKey,
                    expectedRevision = "000000000000000000000000", expectedLessonRevision = "stale-lesson",
                    expectedProjectRevision = "stale-project", expectedAttemptRevision = "stale-attempt",
                    expectedAttributes = new[] {
                        new KeyRevision {key = attributeKey, revision = "0000000000000000"},
                        new KeyRevision {key = "unknown.attribute", revision = "missing"}
                    },
                    observedUtc = DateTime.UtcNow.AddMinutes(-5).ToString("O"), maxAgeSeconds = 30
                });
                Assert.AreEqual("OK", stale.status, stale.detail);
                Assert.IsTrue(stale.context.stale);
                Assert.IsTrue(stale.context.requiresFreshVerification);
                Assert.AreEqual("reverify-required", stale.context.resumeMode);
                StringAssert.StartsWith("Do not replay", stale.context.resumeInstruction);
                Assert.IsTrue(stale.context.conflicts.Any(c => c.scope == "revision"));
                Assert.IsTrue(stale.context.conflicts.Any(c => c.scope == "section" && c.key == "lesson"));
                Assert.IsTrue(stale.context.conflicts.Any(c => c.scope == "section" && c.key == "project"));
                Assert.IsTrue(stale.context.conflicts.Any(c => c.scope == "attempt"));
                Assert.IsTrue(stale.context.conflicts.Any(c => c.scope == "attribute" && c.key == attributeKey));
                Assert.IsTrue(stale.context.conflicts.Any(c => c.scope == "ttl"));
                Assert.IsTrue(stale.context.staleReasons.Contains("section:lesson"));
                Assert.IsTrue(stale.context.items.Any(i => i.StartsWith("context.stale=true", StringComparison.Ordinal)));
                Assert.IsTrue(stale.context.items.Any(i => i.StartsWith("context.changedAttribute=", StringComparison.Ordinal)));
            }
            finally
            {
                DeleteSuffixes(temp);
                DeleteSuffixes(trustFile);
                TutorAttemptLedger.StorePathOverride = oldPath;
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldTrust;
                Lessons.UseDeveloper("");
                try { TutorAutomation.PublishDiscovery(); } catch { }
            }
        }

        [Test]
        public void ContextProjectSourceFactsTrackSavedWorkingTreeRevisionAndNeverExposePaths()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("sourcefacts");
            string dev = "v135-source-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                Lessons.UseDeveloper(dev);
                var first = TutorContext.Capture(null, null, "learner-source");
                var project = first.sections.First(s => s.name == "project");
                Assert.IsTrue(project.facts.Any(f => f.StartsWith("source.revision=", StringComparison.Ordinal)), "source revision fact missing");
                Assert.IsTrue(project.facts.Any(f => f.StartsWith("source.files=", StringComparison.Ordinal)), "source file fact missing");
                Assert.IsTrue(project.attributes.Any(a => a.key == "project.source.revision" && System.Text.RegularExpressions.Regex.IsMatch(a.revision, "^[0-9a-f]{16}$")));
                Assert.IsTrue(first.limitations.Any(l => l.Contains("saved working-tree files")), "source snapshot limitation missing");
                string json = JsonUtility.ToJson(first);
                Assert.IsFalse(json.Contains(Application.dataPath), "context leaked the absolute project data path");
                var repeat = TutorContext.Capture(null, null, "learner-source");
                Assert.AreEqual(first.revision, repeat.revision, "unchanged working tree must keep the snapshot revision stable");
                var unchanged = TutorContext.Capture(first.revision, null, "learner-source");
                Assert.IsTrue(unchanged.unchanged);
            }
            finally
            {
                DeleteSuffixes(temp);
                TutorAttemptLedger.StorePathOverride = oldPath;
                Lessons.UseDeveloper("");
            }
        }
    }
}
