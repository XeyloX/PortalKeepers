using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV116Regression
    {
        [Test]
        public void LearningViewIntegratesStatusEvidenceReviewPreferencesWithoutMutationOrSecrets()
        {
            string dev = "v116-view-" + Guid.NewGuid().ToString("N");
            var target = new GameObject("Checkpoint");
            bool oldCompact = TutorLearningPanel.CompactMode, oldLarge = TutorLearningPanel.LargeText;
            bool oldContrast = TutorLearningPanel.HighContrast, oldRtl = TutorLearningPanel.RightToLeft;
            string oldTrust = TutorAutomation.TrustPathOverride;
            string trustFile = Path.Combine(Path.GetTempPath(), "tutor-v116-trust-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                Assert.IsTrue(LocalBridge.IsReadOnly("learning.view"));
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = trustFile;
                var auth = TutorAutomation.EnableTrust(dev);
                Lessons.UseDeveloper(dev);
                Lessons.Select("first-object");
                var pack = Lessons.FindPack("first-object");
                int before = Lessons.ProgressFor(pack).index;

                TutorLearningPanel.CompactMode = true;
                TutorLearningPanel.LargeText = true;
                TutorLearningPanel.HighContrast = true;
                TutorLearningPanel.RightToLeft = true;
                var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v116-view", action = "learning.view", clientId = auth.clientId, trustKey = auth.trustKey});
                Assert.AreEqual("OK", response.status, response.detail);
                Assert.IsNotNull(response.learning, "learning.view must return the integrated view.");
                Assert.IsTrue(response.learning.readOnly);
                Assert.IsFalse(response.learning.progressMutation);
                Assert.AreEqual("tutor-learning-view-1", response.learning.schema);
                Assert.AreEqual(LocalBridge.Version, response.learning.version);
                Assert.AreEqual("Build a checkpoint", response.learning.objective);
                Assert.AreEqual("exists", response.learning.kind);
                Assert.AreEqual("Checkpoint", response.learning.target);
                Assert.AreEqual("verified-hint-available", response.learning.status);
                Assert.IsFalse(response.learning.complete);
                Assert.IsFalse(response.learning.partial);
                Assert.IsFalse(response.learning.blocked);
                Assert.IsTrue(response.learning.checkPassed);
                StringAssert.Contains("Checkpoint", response.learning.expected);
                StringAssert.Contains("Object present", response.learning.actual);
                Assert.AreEqual("verified", response.learning.implementation);
                Assert.AreEqual("not-assessed", response.learning.knowledge);
                Assert.IsTrue(response.learning.hintAvailable);
                Assert.IsFalse(response.learning.hintRevealed);
                Assert.IsFalse(response.learning.hintTextIncluded);
                Assert.IsFalse(response.learning.rawHintDisclosed);
                Assert.IsTrue(response.learning.highlightAvailable);
                Assert.AreEqual("object", response.learning.highlightKind);
                Assert.AreEqual("Checkpoint", response.learning.highlightTarget);
                Assert.IsTrue(response.learning.compact && response.learning.largeText && response.learning.highContrast && response.learning.rightToLeft);
                Assert.AreEqual(0, response.learning.index);
                Assert.AreEqual(3, response.learning.total);
                Assert.IsNotNull(response.learning.assessment);
                Assert.IsNotNull(response.learning.classification);
                Assert.IsNotNull(response.learning.boundary);
                StringAssert.Contains("review.decks=", string.Join("\n", response.learning.reviewSummary));
                StringAssert.Contains("version=" + LocalBridge.Version, string.Join("\n", response.learning.connectionSummary));
                StringAssert.Contains("view.expected=", string.Join("\n", response.learning.items));
                StringAssert.Contains("view.preferences=compact:True", string.Join("\n", response.learning.items));
                Assert.IsNotNull(response.learning.limitations);
                Assert.GreaterOrEqual(response.learning.limitations.Length, 2);

                string serialized = JsonUtility.ToJson(response.learning) + "\n" + string.Join("\n", response.items ?? Array.Empty<string>());
                Assert.IsFalse(serialized.Contains(pack.steps[0].hint), "Hidden hint text leaked into learning view.");
                Assert.IsFalse(serialized.Contains("Use GameObject > 3D Object"), "Hidden hint wording leaked into learning view.");
                Assert.IsFalse(response.learning.rawHintDisclosed || response.learning.hintTextIncluded);
                Assert.IsFalse(serialized.Contains("trustKey="), "Learning view must not expose trust key values.");
                StringAssert.Contains("trustKeyExposed=false", serialized);
                var trust = TutorAutomation.LoadTrust();
                if (trust != null)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(trust.trustKey));
                    Assert.IsFalse(serialized.Contains(trust.trustKey), "Learning view leaked the local trust key.");
                }
                Assert.AreEqual(before, Lessons.ProgressFor(pack).index, "Viewing must not advance progress.");

                TutorLearningPanel.ResetUiPreferences();
                var defaults = TutorLearningPanel.Capture();
                Assert.IsFalse(defaults.compact || defaults.largeText || defaults.highContrast || defaults.rightToLeft);

                var described = TutorLearningPanel.Describe(pack.steps[0], Lessons.Evaluate(pack.steps[0]));
                Assert.AreEqual(2, described.Length);
                StringAssert.StartsWith("expected=", described[0]);
                StringAssert.StartsWith("actual=", described[1]);

                var review = Review.Summary();
                Assert.IsNotNull(review);
                Assert.IsTrue(review.Any(x => x.StartsWith("review.decks=", StringComparison.Ordinal)));
                Assert.IsTrue(review.Any(x => x.StartsWith("review.concepts=", StringComparison.Ordinal)));
                Assert.IsTrue(review.Any(x => x.StartsWith("review.dueNow=", StringComparison.Ordinal)));
            }
            finally
            {
                TutorLearningPanel.CompactMode = oldCompact;
                TutorLearningPanel.LargeText = oldLarge;
                TutorLearningPanel.HighContrast = oldContrast;
                TutorLearningPanel.RightToLeft = oldRtl;
                TutorAutomation.ClearAllScopes();
                try { TutorAutomation.RevokeTrust(); } catch { }
                TutorAutomation.TrustPathOverride = oldTrust;
                try { if(File.Exists(trustFile)) File.Delete(trustFile); } catch { }
                Lessons.ClearTemporary();
                Lessons.UseDeveloper("");
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
