using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV140TeachingRegression
    {
        private static string NewTempPath(string label) =>
            Path.Combine(Path.GetTempPath(), "tutor-v140-" + label + "-" + Guid.NewGuid().ToString("N") + ".json");
        private static void DeleteSuffixes(string path)
        {
            foreach (string suffix in new[] {"", ".previous", ".tmp", ".corrupt"})
                try { if(File.Exists(path + suffix)) File.Delete(path + suffix); } catch { }
        }

        [Test]
        public void AdaptivePolicyProducesBoundedEvidenceBackedTeachingPlansReadOnly()
        {
            string oldAttempt = TutorAttemptLedger.StorePathOverride;
            string oldMastery = TutorMasteryAssessment.StorePathOverride;
            string attempts = NewTempPath("attempts");
            string mastery = NewTempPath("mastery");
            string dev = "v140-plan-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = attempts;
            TutorMasteryAssessment.StorePathOverride = mastery;
            try
            {
                Lessons.UseDeveloper(dev);
                string packId = "v140-pack-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var pack = new Lessons.Pack {
                    id = packId, title = "V140 adaptive fixture",
                    steps = new[] {
                        new Lessons.Step {
                            text = "Add a collider to Checkpoint.", kind = "component", target = "Checkpoint",
                            component = "BoxCollider", alternatives = new[] {"SphereCollider"}, hint = "PRIVATE_V140_HIDDEN_HINT"
                        }
                    }
                };
                Lessons.SetTemporary(pack);
                TutorAttemptLedger.Record(dev, packId, 0, "practice", "failed", "PRIVATE_V140_ATTEMPT_NOTE_1", true);
                TutorAttemptLedger.Record(dev, packId, 0, "practice", "failed", "PRIVATE_V140_ATTEMPT_NOTE_2", false);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "explanation", packId, "private-source", "PRIVATE_V140_MASTERY_NOTE", true, false, 80, 3);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "ai-assisted-practice", packId, "private-source", "PRIVATE_V140_MASTERY_NOTE_2", false, true, 0, 1);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "implementation-check", packId, "private-source", "PRIVATE_V140_MASTERY_NOTE_3", false, false, 90, 1);
                int before = Lessons.ProgressFor(pack).index;

                var plan = TutorAdaptiveTeaching.Create(packId, 0, "practice", 2, true,
                    new[] {"same issue", "same issue"}, null, "more");

                Assert.IsTrue(plan.readOnly && !plan.automaticProgressMutation && !plan.automaticAdvance && plan.learnerControlledAdvancement);
                Assert.AreEqual(before, Lessons.ProgressFor(pack).index, "Plan must never mutate lesson progress.");
                Assert.AreEqual(2, plan.assistanceLevel, "Requested level stays unchanged.");
                Assert.AreEqual("more", plan.assistancePreference);
                Assert.AreEqual(3, plan.recommendedAssistanceLevel, "Bounded +1 recommendation with struggle evidence.");
                Assert.AreEqual(3, plan.hint.progressiveSteps.Length, "Progressive support remains tied to requested level only.");
                Assert.IsNotNull(plan.assistanceAdaptation);
                Assert.AreEqual(2, plan.assistanceAdaptation.requestedLevel);
                Assert.AreEqual(3, plan.assistanceAdaptation.recommendedLevel);
                Assert.IsTrue(plan.assistanceAdaptation.bounded && !plan.assistanceAdaptation.automaticChange && plan.assistanceAdaptation.learnerControlled);
                Assert.IsFalse(plan.hint.rawHintDisclosed || plan.hint.revealed);
                Assert.IsTrue(plan.hint.redacted);

                Assert.AreEqual(2, plan.repeatedMistakes.Length, "Durable repeated failure and repeated reported issue are both visible.");
                CollectionAssert.Contains(plan.repeatedMistakes, "step 0 practice");
                CollectionAssert.Contains(plan.repeatedMistakes, "same issue");
                Assert.AreEqual(1, plan.recurringMistakes.Length, "Legacy recurringMistakes stays caller-history-only.");
                Assert.AreEqual(2, plan.priorAttempts.Length);
                Assert.IsNotNull(plan.mistakePlan);
                Assert.AreEqual(1, plan.mistakePlan.repeatedCount);
                Assert.AreEqual("practice", plan.mistakePlan.evidence[0].kind);
                Assert.AreEqual(2, plan.mistakePlan.evidence[0].count);
                Assert.AreEqual(1, plan.mistakePlan.evidence[0].independentCount);
                Assert.AreEqual(1, plan.mistakePlan.evidence[0].assistedCount);
                Assert.IsTrue(plan.mistakePlan.evidence[0].repeated);

                Assert.IsNotNull(plan.evidence);
                Assert.IsTrue(plan.evidence.attemptHistoryAvailable && plan.evidence.masteryAvailable);
                Assert.AreEqual(1, plan.evidence.independentAttempts);
                Assert.AreEqual(1, plan.evidence.assistedOrUnmarkedAttempts);
                Assert.AreEqual(1, plan.evidence.masteryIndependentCount);
                Assert.AreEqual(1, plan.evidence.masteryAiAssistedCount);
                Assert.AreEqual(1, plan.evidence.masteryIndependentLearning);
                Assert.AreEqual(1, plan.evidence.masteryAssistedPractice);
                Assert.AreEqual(1, plan.evidence.masteryIndependentUnderstanding);
                Assert.AreEqual(0, plan.evidence.masteryIndependentApplication);
                Assert.AreEqual(1, plan.evidence.masteryImplementationChecks);
                Assert.IsTrue(plan.evidence.recommendation.Contains("unaided"));
                Assert.IsTrue(plan.evidence.boundary.Contains("never prove mastery"));
                Assert.IsNotNull(plan.masteryEvidence);
                Assert.AreEqual(3, plan.masteryEvidence.total);
                Assert.AreEqual(1, plan.masteryEvidence.independentLearningEvidence);
                Assert.AreEqual(1, plan.masteryEvidence.aiAssistedPracticeEvidence);

                Assert.IsNotNull(plan.prerequisitePlan);
                Assert.IsFalse(plan.prerequisitePlan.blocked);
                Assert.IsFalse(plan.prerequisitePlan.hasPrerequisite, "Pack with no declared prerequisite must not invent one.");
                Assert.IsTrue(plan.prerequisitePlan.recommendation.Contains("foundational sub-skill"),
                    "Repeated failures without a named prerequisite recommend revisiting a foundational sub-skill.");
                Assert.IsTrue(plan.prerequisiteAction.Contains("foundational sub-skill"));

                Assert.AreEqual(2, plan.validSolutions.Length, "Concrete accepted component solutions are derived from the step.");
                Assert.IsTrue(plan.validSolutions[0].Contains("Add BoxCollider to 'Checkpoint'."));
                Assert.IsTrue(plan.validSolutions[1].Contains("Add SphereCollider to 'Checkpoint'."));
                Assert.AreEqual(3, plan.alternatives.Length, "Legacy alternatives stays bounded to three with concrete solutions first.");
                Assert.IsTrue(plan.alternatives[0].Contains("BoxCollider") || plan.alternatives[0].Contains("SphereCollider"));

                Assert.IsNotNull(plan.failure);
                Assert.IsTrue(plan.failure.available);
                Assert.IsTrue(plan.failure.expected.Contains("BoxCollider"));
                Assert.IsTrue(plan.failure.observed.Length > 0);
                Assert.IsTrue(plan.failure.hypothesis.Length > 0);
                Assert.IsTrue(plan.failure.nextCheck.Contains("re-run"));
                Assert.AreEqual(plan.failure.summary, plan.failureExplanation);
                Assert.AreEqual(plan.failure.hypothesis, plan.failureHypothesis);

                Assert.IsNotNull(plan.learningContract);
                Assert.AreEqual("tutor-learning-contract-1", plan.learningContract.schema);
                Assert.IsTrue(plan.learningContract.readOnly && plan.learningContract.learnerControlled);
                Assert.IsTrue(plan.learningContract.checksNeverProveMastery && plan.learningContract.hiddenHintsProtected);
                Assert.IsFalse(plan.learningContract.automaticProgressMutation || plan.learningContract.automaticAdvance);
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("assistance.preference=more", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("assistance.recommended=3", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("repeatedMistakes=2", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("validSolutions=2", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("failure.available=true", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("evidence.independentAttempts=1", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("learningContract.schema=tutor-learning-contract-1", StringComparison.Ordinal)));
                string json = JsonUtility.ToJson(plan) + "\n" + string.Join("\n", plan.items);
                Assert.IsFalse(json.Contains("PRIVATE_V140_HIDDEN_HINT"));
                Assert.IsFalse(json.Contains("PRIVATE_V140_ATTEMPT_NOTE"));
                Assert.IsFalse(json.Contains("PRIVATE_V140_MASTERY_NOTE"));
                Assert.IsFalse(json.Contains("private-source"));
                Assert.IsFalse(json.Contains(dev));
                Assert.IsFalse(json.Contains(Application.dataPath));
            }
            finally
            {
                Lessons.ClearTemporary();
                DeleteSuffixes(attempts);
                DeleteSuffixes(mastery);
                TutorAttemptLedger.StorePathOverride = oldAttempt;
                TutorMasteryAssessment.StorePathOverride = oldMastery;
                Lessons.UseDeveloper("");
            }
        }

        [Test]
        public void PrerequisiteAndLessPreferenceStayAdvisoryAndValidated()
        {
            string oldAttempt = TutorAttemptLedger.StorePathOverride;
            string oldMastery = TutorMasteryAssessment.StorePathOverride;
            string attempts = NewTempPath("prereq-attempts");
            string mastery = NewTempPath("prereq-mastery");
            string dev = "v140-prereq-" + Guid.NewGuid().ToString("N");
            TutorAttemptLedger.StorePathOverride = attempts;
            TutorMasteryAssessment.StorePathOverride = mastery;
            try
            {
                Lessons.UseDeveloper(dev);
                string packId = "v140-blocked-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var pack = new Lessons.Pack {
                    id = packId, title = "V140 blocked prerequisite fixture", requires = "first-object",
                    steps = new[] {
                        new Lessons.Step {text = "Detect overlap.", kind = "trigger", target = "Checkpoint",
                            component = "BoxCollider", alternatives = new[] {"SphereCollider"}, hint = "PRIVATE_PREREQ_HINT"}
                    }
                };
                Lessons.SetTemporary(pack);
                int before = Lessons.ProgressFor(pack).index;
                var plan = TutorAdaptiveTeaching.Create(packId, 0, "teaching", 3, false, null, null, "less");
                Assert.IsTrue(plan.prerequisiteBlocked);
                Assert.AreEqual("prerequisite-gap", plan.classification);
                Assert.IsTrue(plan.oneNextStep.Contains("first-object"));
                Assert.AreEqual("first-object", plan.prerequisite);
                Assert.AreEqual(3, plan.assistanceLevel);
                Assert.AreEqual(3, plan.recommendedAssistanceLevel, "Less cannot lower assistance while prerequisite-blocked.");
                Assert.AreEqual(3, plan.hint.progressiveSteps.Length);
                Assert.IsNotNull(plan.prerequisitePlan);
                Assert.IsTrue(plan.prerequisitePlan.blocked && plan.prerequisitePlan.hasPrerequisite);
                Assert.AreEqual("first-object", plan.prerequisitePlan.prerequisiteId);
                Assert.AreEqual("Build a checkpoint", plan.prerequisitePlan.prerequisiteTitle);
                Assert.IsTrue(plan.prerequisitePlan.recommendation.Contains("first-object"));
                Assert.IsTrue(plan.prerequisitePlan.action.Contains("small verified example"));
                Assert.IsTrue(plan.prerequisiteAction.Length > 0);
                Assert.AreEqual("Build a checkpoint", plan.prerequisiteTitle);
                Assert.AreEqual(before, Lessons.ProgressFor(pack).index);
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("prerequisite.progressMutation=false", StringComparison.Ordinal)));
                Assert.IsTrue(plan.items.Any(i => i.StartsWith("prerequisite.blocked=true", StringComparison.Ordinal)));
                Assert.IsFalse(JsonUtility.ToJson(plan).Contains("PRIVATE_PREREQ_HINT"));

                Assert.Throws<ArgumentException>(() => TutorAdaptiveTeaching.Create(packId, 0, "teaching", 2, false, null, null, "always"));
                Assert.Throws<ArgumentException>(() => TutorAdaptiveTeaching.Create(null, -1, "teaching", 2, false, null, null, "always"));
                Lessons.UseDeveloper(dev + "-none");
                var noLesson = TutorAdaptiveTeaching.Create(null, -1, "teaching", 2, false, null, null, "more");
                Assert.AreEqual("no-lesson", noLesson.classification);
                Assert.AreEqual("more", noLesson.assistancePreference);
                Assert.AreEqual(2, noLesson.recommendedAssistanceLevel);
                Assert.IsNotNull(noLesson.mistakePlan);
                Assert.IsNotNull(noLesson.assistanceAdaptation);
                Assert.IsNotNull(noLesson.prerequisitePlan);
                Assert.IsNotNull(noLesson.evidence);
                Assert.IsNotNull(noLesson.failure);
                Assert.IsNotNull(noLesson.learningContract);
                Assert.IsFalse(noLesson.failure.available);
                Assert.IsTrue(noLesson.validSolutions.Length == 0);
            }
            finally
            {
                Lessons.ClearTemporary();
                DeleteSuffixes(attempts);
                DeleteSuffixes(mastery);
                TutorAttemptLedger.StorePathOverride = oldAttempt;
                TutorMasteryAssessment.StorePathOverride = oldMastery;
                Lessons.UseDeveloper("");
            }
        }

        [Test]
        public void LessonContinuitySeparatesIndependenceAndGroupsFailuresWithPrivacy()
        {
            string oldPath = TutorAttemptLedger.StorePathOverride;
            string temp = NewTempPath("continuity");
            TutorAttemptLedger.StorePathOverride = temp;
            try
            {
                TutorAttemptLedger.Record("learner-v140", "first-object", 1, "practice", "failed", "PRIVATE_V140_LEDGER_A", true);
                TutorAttemptLedger.Record("learner-v140", "first-object", 1, "practice", "blocked", "PRIVATE_V140_LEDGER_B", false);
                TutorAttemptLedger.Record("learner-v140", "first-object", 0, "diagnostic", "failed", "PRIVATE_V140_LEDGER_C", false);
                TutorAttemptLedger.Record("learner-v140", "first-object", 0, "practice", "passed", "PRIVATE_V140_LEDGER_D", true);
                TutorAttemptLedger.Record("other-v140", "first-object", 0, "practice", "failed", "PRIVATE_OTHER_LEARNER", true);
                TutorAttemptLedger.Record("learner-v140", "trigger-zone", 0, "practice", "failed", "PRIVATE_V140_LEDGER_OTHER_LESSON", false);
                var c = TutorAttemptLedger.GetLessonContinuity("learner-v140", "first-object");
                Assert.AreEqual("tutor-attempt-continuity-1", c.schema);
                Assert.AreEqual(4, c.total);
                Assert.AreEqual(1, c.passed);
                Assert.AreEqual(2, c.failed);
                Assert.AreEqual(1, c.blocked);
                Assert.AreEqual(2, c.independentCount);
                Assert.AreEqual(2, c.assistedOrUnmarkedCount);
                Assert.AreEqual(1, c.independentPassed);
                Assert.AreEqual(0, c.assistedOrUnmarkedPassed);
                Assert.AreEqual(1, c.independentFailedOrBlocked);
                Assert.AreEqual(2, c.assistedOrUnmarkedFailedOrBlocked);
                Assert.AreEqual(2, c.failureGroupCount);
                Assert.AreEqual(2, c.totalFailureGroupCount);
                Assert.AreEqual(2, c.failureGroups.Length);
                Assert.AreEqual(1, c.failureGroups[0].stepIndex);
                Assert.AreEqual("practice", c.failureGroups[0].kind);
                Assert.AreEqual(1, c.failureGroups[0].failed);
                Assert.AreEqual(1, c.failureGroups[0].blocked);
                Assert.AreEqual(2, c.failureGroups[0].count);
                Assert.AreEqual(1, c.failureGroups[0].independentCount);
                Assert.AreEqual(1, c.failureGroups[0].assistedOrUnmarkedCount);
                Assert.AreEqual(0, c.failureGroups[1].stepIndex);
                Assert.AreEqual("diagnostic", c.failureGroups[1].kind);
                Assert.AreEqual(1, c.failureGroups[1].count);
                Assert.AreEqual(0, c.failureGroups[1].independentCount);
                Assert.AreEqual(1, c.failureGroups[1].assistedOrUnmarkedCount);
                Assert.AreEqual(2, c.mistakes.Length, "Legacy failed-by-kind groups stay unchanged.");
                Assert.AreEqual(1, c.mistakes.First(m => m.kind == "practice").count);
                Assert.AreEqual(1, c.mistakes.First(m => m.kind == "diagnostic").count);
                Assert.IsTrue(c.items.Any(i => i.StartsWith("attemptContinuity.independence=independent:2", StringComparison.Ordinal)));
                Assert.IsTrue(c.items.Any(i => i.StartsWith("attemptContinuity.failureGroups=returned:2;total:2", StringComparison.Ordinal)));
                Assert.IsTrue(c.items.Any(i => i.StartsWith("attemptContinuity.failureGroup=step=1;kind=practice;failed=1;blocked=1;count=2;independent=1;assistedOrUnmarked=1", StringComparison.Ordinal)));
                Assert.IsTrue(c.readOnly && c.bounded && !c.progressMutation);
                string json = JsonUtility.ToJson(c) + "\n" + string.Join("\n", c.items);
                Assert.IsFalse(json.Contains("PRIVATE_"));
                Assert.IsFalse(json.Contains("other-v140"));
                Assert.IsFalse(json.Contains("learner-v140"));
            }
            finally
            {
                DeleteSuffixes(temp);
                TutorAttemptLedger.StorePathOverride = oldPath;
            }
        }

        [Test]
        public void MasteryLessonEvidenceSummaryIsFilteredBoundedAndReadOnly()
        {
            string oldPath = TutorMasteryAssessment.StorePathOverride;
            string temp = NewTempPath("mastery");
            string dev = "v140-mastery-" + Guid.NewGuid().ToString("N");
            TutorMasteryAssessment.StorePathOverride = temp;
            try
            {
                string lesson = "first-object";
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "explanation", lesson, "private-source-a", "PRIVATE_MASTERY_A", true, false, 82, 3);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "independent-application", lesson, "private-source-b", "PRIVATE_MASTERY_B", true, false, 61, 2);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "ai-assisted-practice", lesson, "private-source-c", "PRIVATE_MASTERY_C", false, true, 0, 1);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "implementation-check", lesson, "private-source-d", "PRIVATE_MASTERY_D", false, false, 95, 1);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "diagnostic-test", lesson, "private-source-e", "PRIVATE_MASTERY_E", false, false, 40, 1);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "completion", lesson, "private-source-f", "PRIVATE_MASTERY_F", false, false, 0, 1);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "review", lesson, "private-source-g", "PRIVATE_MASTERY_G", false, false, 0, 1);
                TutorMasteryAssessment.RecordEvidence(dev, "colliders-triggers", "explanation", "other-lesson", "private-source-h", "PRIVATE_MASTERY_H", true, false, 90, 3);
                TutorMasteryAssessment.RecordEvidence("other-student", "colliders-triggers", "explanation", lesson, "private-source-i", "PRIVATE_MASTERY_I", true, false, 90, 3);
                int beforeCount = TutorMasteryAssessment.Capture(dev).evidenceCount;
                var summary = TutorMasteryAssessment.GetLessonEvidence(dev, lesson);
                Assert.AreEqual("tutor-lesson-evidence-1", summary.schema);
                Assert.IsTrue(summary.available && summary.readOnly && summary.bounded && !summary.progressMutation);
                Assert.AreEqual(7, summary.total);
                Assert.AreEqual(2, summary.independentCount);
                Assert.AreEqual(1, summary.aiAssistedCount);
                Assert.AreEqual(2, summary.independentLearningEvidence);
                Assert.AreEqual(1, summary.independentUnderstandingEvidence);
                Assert.AreEqual(1, summary.independentApplicationEvidence);
                Assert.AreEqual(1, summary.independentBelowThresholdEvidence);
                Assert.AreEqual(1, summary.implementationCheckEvidence);
                Assert.AreEqual(1, summary.diagnosticTestEvidence);
                Assert.AreEqual(1, summary.completionOrTimeEvidence);
                Assert.AreEqual(1, summary.aiAssistedPracticeEvidence);
                Assert.AreEqual(1, summary.reviewEvidence);
                CollectionAssert.AreEquivalent(new[] {"ai-assisted-practice", "completion", "diagnostic-test", "explanation", "implementation-check", "independent-application", "review"}, summary.evidenceKinds);
                Assert.AreEqual(beforeCount, TutorMasteryAssessment.Capture(dev).evidenceCount, "Read-only summary must not mutate store.");
                string json = JsonUtility.ToJson(summary) + "\n" + string.Join("\n", summary.items);
                Assert.IsFalse(json.Contains("PRIVATE_MASTERY_"));
                Assert.IsFalse(json.Contains("private-source"));
                Assert.IsFalse(json.Contains(dev));
                Assert.IsFalse(json.Contains("other-student"));
                Assert.Throws<ArgumentException>(() => TutorMasteryAssessment.GetLessonEvidence("bad student!", lesson));
            }
            finally
            {
                DeleteSuffixes(temp);
                TutorMasteryAssessment.StorePathOverride = oldPath;
            }
        }
    }
}
