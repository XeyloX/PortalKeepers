using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV115Regression
    {
        [Test]
        public void AdaptivePlanEnforcesModesLevelsHintPrivacyHistoryAndReadOnlyProgress()
        {
            string dev = "v115-" + Guid.NewGuid().ToString("N");
            var target = new GameObject("V115AdaptiveTarget");
            try
            {
                Lessons.UseDeveloper(dev);
                var pack = new Lessons.Pack {
                    id = "v115-" + Guid.NewGuid().ToString("N").Substring(0, 8), title = "Adaptive fixture",
                    steps = new[] {
                        new Lessons.Step {text = "Verify V115AdaptiveTarget exists.", kind = "exists", target = target.name,
                            hint = "PRIVATE_HINT_NEVER_DISCLOSE"},
                        new Lessons.Step {text = "Explain how the scene setup works.", kind = "reviewCheckpoint",
                            hint = "SECOND_PRIVATE_HINT"}
                    }
                };
                Lessons.SetTemporary(pack);
                int before = Lessons.ProgressFor(pack).index;

                foreach(string mode in TutorAdaptiveTeaching.Modes)
                {
                    for(int level = 0; level <= 5; level++)
                    {
                        bool independent = level % 2 == 0 && mode == "practice";
                        var plan = TutorAdaptiveTeaching.Create(pack.id, 0, mode, level, independent, new[] {"forgot jump", "forgot jump", "wrong axis"});
                        Assert.AreEqual(TutorAdaptiveTeaching.Schema, plan.schema);
                        Assert.AreEqual(LocalBridge.Version, plan.version);
                        Assert.AreEqual(mode, plan.mode);
                        Assert.AreEqual(level, plan.assistanceLevel);
                        Assert.IsTrue(plan.readOnly && !plan.automaticProgressMutation && !plan.automaticAdvance && plan.learnerControlledAdvancement);
                        Assert.AreEqual(level + 1, plan.hint.progressiveSteps.Length);
                        Assert.IsTrue(plan.hint.redacted && !plan.hint.rawHintDisclosed);
                        Assert.IsFalse(plan.hint.revealed);
                        Assert.IsTrue(plan.aiAssisted == !independent);
                        Assert.AreEqual(3, plan.alternatives.Length);
                        Assert.AreEqual(1, plan.recurringMistakes.Length);
                        Assert.AreEqual("forgot jump", plan.recurringMistakes[0]);
                        Assert.AreEqual(3, plan.priorAttempts.Length);
                        Assert.IsTrue(plan.classification == "implementation-verified-knowledge-pending" || plan.classification == "diagnostic-observation-only");
                        Assert.AreEqual("verified", plan.implementation);
                        Assert.AreEqual("not-assessed", plan.knowledge);
                        Assert.IsFalse(plan.complete || plan.partialObjective || plan.prerequisiteBlocked);
                        Assert.IsTrue(plan.assessmentBoundary.Contains("implementation evidence"));
                        Assert.IsTrue(plan.explanationBoundary.Contains(independent ? "Independent evidence" : "AI-assisted practice"));
                        Assert.IsFalse(JsonUtility.ToJson(plan).Contains("PRIVATE_HINT_NEVER_DISCLOSE"));
                        Assert.IsFalse(JsonUtility.ToJson(plan).Contains("SECOND_PRIVATE_HINT"));
                        Assert.IsTrue(plan.items.Any(x => x == "hint.rawHintDisclosed=false"));
                        Assert.IsTrue(plan.items.Any(x => x == "hint.redacted=true"));
                        if(mode == "diagnostic") Assert.IsTrue(plan.oneNextStep.Contains("do not change progress"));
                        else Assert.IsTrue(plan.oneNextStep.Length > 10);
                    }
                }
                int afterDiagnostics = Lessons.ProgressFor(pack).index;
                Assert.AreEqual(before, afterDiagnostics, "Planning must never advance lesson progress.");

                var review = TutorAdaptiveTeaching.Create(pack.id, 1, "review", 3, true);
                Assert.AreEqual("reviewCheckpoint", review.stepKind);
                Assert.AreEqual("knowledge-evidence-required", review.classification);
                Assert.IsTrue(review.oneNextStep.Contains("learner"));
                Assert.IsTrue(review.hint.redacted && !review.hint.rawHintDisclosed);

                Assert.Throws<ArgumentException>(() => TutorAdaptiveTeaching.Create(pack.id, 0, "cheat-mode", 2));
                Assert.Throws<ArgumentException>(() => TutorAdaptiveTeaching.Create(pack.id, 0, "teaching", -1));
                Assert.Throws<ArgumentException>(() => TutorAdaptiveTeaching.Create(pack.id, 0, "teaching", 6));

                Lessons.UseDeveloper("v115-blocked-" + Guid.NewGuid().ToString("N"));
                int blockedBefore = Lessons.ProgressFor(Lessons.FindPack("trigger-zone")).index;
                var blocked = TutorAdaptiveTeaching.Create("trigger-zone", 0, "teaching", 2);
                Assert.IsTrue(blocked.prerequisiteBlocked);
                Assert.AreEqual("prerequisite-gap", blocked.classification);
                Assert.IsTrue(blocked.oneNextStep.Contains("first-object"));
                Assert.AreEqual("first-object", blocked.prerequisite);
                Assert.IsTrue(blocked.adaptiveDifficulty.StartsWith("foundational", StringComparison.Ordinal));
                Assert.IsTrue(blocked.practiceExercise.Contains("prerequisite"));
                Assert.AreEqual(blockedBefore, Lessons.ProgressFor(Lessons.FindPack("trigger-zone")).index);

                string oldTrust115 = TutorAutomation.TrustPathOverride;
                string trustFile115 = Path.Combine(Path.GetTempPath(), "tutor-v115-trust-" + Guid.NewGuid().ToString("N") + ".json");
                TutorAutomation.TrustPathOverride = trustFile115;
                string trustKey115 = TutorAutomation.EnableTrust(dev).trustKey;
                Lessons.UseDeveloper(dev);
                Lessons.SetTemporary(pack);
                Assert.IsTrue(LocalBridge.IsReadOnly("teaching.plan"));
                var response = LocalBridge.Inspect(new LocalBridge.Request {
                    id = "v115-plan", action = "teaching.plan", lesson = pack.id, index = 0,
                    mode = "practice", assistanceLevel = 2, independent = true, clientId = dev, trustKey = trustKey115,
                    history = new[] {"forgot jump", "forgot jump"}
                });
                Assert.AreEqual("OK", response.status, response.detail);
                Assert.IsNotNull(response.teaching);
                Assert.AreEqual(TutorAdaptiveTeaching.Schema, response.teaching.schema);
                Assert.AreEqual("practice", response.teaching.mode);
                Assert.AreEqual(2, response.teaching.assistanceLevel);
                Assert.IsTrue(response.teaching.independent && !response.teaching.aiAssisted);
                Assert.IsTrue(response.teaching.hint.redacted && !response.teaching.hint.rawHintDisclosed);
                string text = JsonUtility.ToJson(response);
                Assert.IsFalse(text.Contains("PRIVATE_HINT_NEVER_DISCLOSE"));
                Assert.IsFalse(text.Contains("SECOND_PRIVATE_HINT"));
                Assert.IsTrue(response.items.Any(x => x.StartsWith("classification=", StringComparison.Ordinal)));
                Assert.IsTrue(response.evidence != null && response.evidence.schema == TutorEvidence.Schema);
                Assert.AreEqual(before, Lessons.ProgressFor(pack).index);
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldTrust115;
                try { if(File.Exists(trustFile115)) File.Delete(trustFile115); } catch { }
                TutorAutomation.PublishDiscovery();
            }
            finally
            {
                Lessons.ClearTemporary();
                Lessons.UseDeveloper("");
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
