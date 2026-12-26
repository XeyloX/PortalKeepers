using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV17Regression
    {
        [Test]
        public void TemporaryDiagnosticLessonsAuditAndAssessWithoutAdvancingProgress()
        {
            string dev = "v17-diag-" + Guid.NewGuid().ToString("N");
            var target = new GameObject("V17AuditTarget");
            try
            {
                Lessons.UseDeveloper(dev);
                var pack = new Lessons.Pack {
                    id = "diagnostic-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    title = "Diagnostic lesson",
                    steps = new[] {
                        new Lessons.Step {text = "Verify the audit target exists.", kind = "exists", target = target.name,
                            hint = "Secret unrevealed hint that inspection must not disclose."},
                        new Lessons.Step {text = "Explain the implementation.", kind = "reviewCheckpoint",
                            hint = "Another hidden hint."}
                    }
                };
                Assert.AreEqual(pack.id, Lessons.SetTemporary(pack));
                Assert.IsTrue(Lessons.TemporaryActive);
                var audit = TutorTeaching.Audit(pack);
                Assert.IsTrue(audit.readOnly && audit.portable && audit.hintsRedacted);
                Assert.AreEqual(2, audit.stepCount);
                Assert.AreEqual(2, audit.hintCount);
                Assert.IsFalse(JsonUtility.ToJson(audit).Contains("Secret unrevealed hint"));
                Assert.IsFalse(JsonUtility.ToJson(audit).Contains("Another hidden hint"));

                int before = Lessons.ProgressFor(pack).index;
                var diagnostic = TutorTeaching.Diagnose(pack);
                Assert.IsTrue(diagnostic.readOnly);
                Assert.IsFalse(diagnostic.progressMutation);
                Assert.AreEqual(1, diagnostic.passedCount);
                Assert.AreEqual(1, diagnostic.failedCount);
                Assert.IsFalse(JsonUtility.ToJson(diagnostic).Contains("Secret unrevealed hint"));
                Assert.AreEqual(0, diagnostic.steps[0].index);
                Assert.IsFalse(diagnostic.steps[1].passed);
                Assert.AreEqual(before, Lessons.ProgressFor(pack).index);

                var ready = TutorTeaching.Assess(pack.id, 0);
                Assert.IsTrue(ready.checkPassed);
                Assert.AreEqual("verified", ready.implementation);
                Assert.AreEqual("not-assessed", ready.knowledge);
                Assert.AreEqual("ready-to-advance", ready.status);
                Assert.IsFalse(ready.complete || ready.partial || ready.blocked);

                Lessons.ProgressFor(pack).index = 1;
                var partial = TutorTeaching.Assess(pack.id, 1);
                Assert.IsTrue(partial.partial && !partial.complete);
                Assert.AreEqual("partial", partial.status);
                Assert.AreEqual("external-review", partial.implementation);
                Assert.AreEqual("awaiting-review", partial.knowledge);
                Assert.AreEqual(0, before);

                var bad = new Lessons.Pack {
                    id = "bad pack!",
                    title = "Unsafe",
                    steps = new[] {new Lessons.Step {text = "Asset", kind = "asset", target = "../Evil/Asset.asset"}}
                };
                var portable = TutorTeaching.ValidatePortable(bad);
                Assert.IsTrue(portable.Any(i => i.code == "unsafe-target"));
                Assert.IsTrue(portable.Any(i => i.code == "asset-path"));
                Assert.IsTrue(portable.Any(i => i.code == "id-format"));
                Assert.IsFalse(TutorTeaching.Audit(bad).portable);
            }
            finally
            {
                Lessons.ClearTemporary();
                Lessons.UseDeveloper("");
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void MeasuredRuntimeExplanationsSeparateMeasuredBasisFromHypothesis()
        {
            var measured = TutorTeaching.ExplainRuntime(new RuntimeChecks.Check {
                label = "frame-time", passed = false, actual = "33.3", expected = "<= 16.6", unit = "ms",
                tolerance = .1f, explanation = "Measured frame time exceeded budget.", explanationBasis = "measured"
            });
            Assert.IsTrue(measured.measured);
            Assert.AreEqual("measured", measured.explanationBasis);
            Assert.AreEqual("33.3", measured.actual);
            Assert.AreEqual("<= 16.6", measured.expected);
            Assert.AreEqual("ms", measured.unit);
            Assert.AreEqual("needs-work", measured.status);
            Assert.IsFalse(measured.explanation.Contains("likely"));

            var inferred = TutorTeaching.ExplainRuntime(new RuntimeChecks.Check {
                label = "jump-height", passed = false, actual = "0.4", expected = "1.0", unit = "m",
                explanation = "Observed height was below the plan.", explanationBasis = "inferred",
                likelyCause = "Jump impulse may be too small."
            });
            Assert.IsFalse(inferred.measured);
            Assert.AreEqual("inferred", inferred.explanationBasis);
            Assert.AreEqual("Jump impulse may be too small.", inferred.hypothesis);

            var passed = TutorTeaching.ExplainRuntime(new RuntimeChecks.Check {
                label = "rotation", passed = true, actual = "0.2", expected = "0", unit = "degrees",
                explanationBasis = "measured"
            });
            Assert.AreEqual("verified", passed.status);
            Assert.AreEqual("", passed.hypothesis);
        }

        [Test]
        public void DeveloperProfilesHintsDeferredIssuesAndRemoteWindowControlsAreIsolated()
        {
            string suffix = Guid.NewGuid().ToString("N");
            string devA = "v17-a-" + suffix, devB = "v17-b-" + suffix, devHints = "v17-h-" + suffix, devIssues = "v17-i-" + suffix;
            string pathA = null, pathB = null, pathHints = null, pathIssues = null;
            string issueFile = TutorTeaching.IssueStorePath;
            bool issueExisted = File.Exists(issueFile);
            byte[] issueBackup = issueExisted ? File.ReadAllBytes(issueFile) : null;
            try
            {
                Lessons.UseDeveloper(devA);
                pathA = Lessons.ActiveDeveloperStorage;
                Assert.AreEqual(devA, Lessons.ActiveDeveloper);
                Lessons.Select("trigger-zone");
                Assert.IsTrue(File.Exists(pathA));
                Assert.GreaterOrEqual(Lessons.ProgressEntryCount(), 1);

                Lessons.UseDeveloper(devB);
                pathB = Lessons.ActiveDeveloperStorage;
                Assert.AreNotEqual(pathA, pathB);
                Assert.AreEqual(0, Lessons.ProgressEntryCount());
                var bCurrent = Lessons.Current();
                Assert.IsTrue(bCurrent.items.Contains("id=none"));
                Assert.IsTrue(bCurrent.items.Contains("selected=false"));
                Assert.IsFalse(bCurrent.items.Contains("id=first-object"));

                Lessons.UseDeveloper(devA);
                var aCurrent = Lessons.Current();
                Assert.IsTrue(aCurrent.items.Contains("id=trigger-zone"));
                Assert.IsTrue(aCurrent.items.Contains("selected=true"));
                Assert.IsTrue(aCurrent.items.Contains("prerequisite=first-object (incomplete)"));

                Lessons.UseDeveloper(devHints);
                pathHints = Lessons.ActiveDeveloperStorage;
                Lessons.Select("first-object");
                var hintCurrent = Lessons.Current();
                string hintText = string.Join("\n", hintCurrent.items);
                Assert.IsFalse(hintText.Contains("GameObject > 3D Object"));
                Assert.IsTrue(hintCurrent.items.Contains("hintAvailable=true"));
                Assert.IsTrue(hintCurrent.items.Contains("hintRevealed=false"));
                var starterAudit = TutorTeaching.Audit(Lessons.FindPack("first-object"));
                Assert.IsTrue(starterAudit.hintsRedacted);
                Assert.IsFalse(JsonUtility.ToJson(starterAudit).Contains("3D Object"));

                Lessons.UseDeveloper(devIssues);
                pathIssues = Lessons.ActiveDeveloperStorage;
                int progressBefore = Lessons.ProgressFor(Lessons.FindPack("first-object")).index;
                int openBefore = TutorTeaching.Issues().open;
                var gameplay = TutorTeaching.AddDeferredIssue("gameplay", "Jump feels delayed in this project.", "first-object", 1);
                var tutor = TutorTeaching.AddDeferredIssue("tutor", "Explain interpolation before continuing.", "first-object", 2);
                var afterAdd = TutorTeaching.Issues();
                Assert.AreEqual(openBefore + 2, afterAdd.open);
                Assert.IsTrue(afterAdd.items.Any(i => i.id == gameplay.id && i.category == "gameplay" && i.lesson == "first-object"));
                Assert.IsTrue(afterAdd.items.Any(i => i.id == tutor.id && i.category == "tutor"));
                TutorTeaching.ResolveDeferredIssue(gameplay.id, "Retuned in a later gameplay task.");
                var afterResolve = TutorTeaching.Issues();
                Assert.AreEqual(openBefore + 1, afterResolve.open);
                Assert.IsTrue(afterResolve.items.Any(i => i.id == gameplay.id && i.status == "resolved" &&
                    i.resolution == "Retuned in a later gameplay task."));
                Assert.AreEqual(progressBefore, Lessons.ProgressFor(Lessons.FindPack("first-object")).index);
                Assert.Throws<ArgumentException>(() => TutorTeaching.AddDeferredIssue("unknown", "x", "first-object", 0));
                Assert.Throws<ArgumentException>(() => TutorTeaching.AddDeferredIssue("tutor", new string('x', 241), "first-object", 0));
                Assert.Throws<ArgumentException>(() => TutorTeaching.ResolveDeferredIssue("missing", "x"));

                if(SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var window = StudyWindow.ShowView(true);
                    Assert.IsNotNull(window);
                    var opened = StudyWindow.StateItems();
                    Assert.IsTrue(opened.Contains("window=Tutor Study"));
                    Assert.IsTrue(opened.Contains("open=true"));
                    Assert.IsTrue(opened.Contains("view=lessons"));
                    Assert.IsTrue(StudyWindow.RemoteControl("review").Contains("view=review"));
                    Assert.IsTrue(StudyWindow.RemoteControl("lessons").Contains("view=lessons"));
                    Assert.IsTrue(StudyWindow.RemoteControl("refresh").Contains("view=lessons"));
                    Assert.Throws<ArgumentException>(() => StudyWindow.RemoteControl("next"));
                    Assert.IsFalse(string.Join("\n", StudyWindow.StateItems()).Contains("3D Object"));
                }
                else
                {
                    var closed = StudyWindow.StateItems();
                    Assert.IsTrue(closed.Contains("window=Tutor Study"));
                    Assert.IsTrue(closed.Contains("open=false"));
                    Assert.IsTrue(closed.Contains("view=closed"));
                    Assert.Throws<ArgumentException>(() => StudyWindow.RemoteControl("next"));
                    Assert.IsFalse(string.Join("\n", closed).Contains("3D Object"));
                }
            }
            finally
            {
                Lessons.ClearTemporary();
                Lessons.UseDeveloper("");
                foreach(var path in new[] {pathA, pathB, pathHints, pathIssues})
                    if(!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
                if(issueExisted) File.WriteAllBytes(issueFile, issueBackup);
                else if(File.Exists(issueFile)) File.Delete(issueFile);
                foreach(var window in Resources.FindObjectsOfTypeAll<StudyWindow>()) UnityEngine.Object.DestroyImmediate(window);
            }
        }
    }
}
