using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV1371UsabilityRegression
    {
        private static string NewDev(string label) => "v1371-" + label + "-" + Guid.NewGuid().ToString("N");
        private static string NewTrustPath(string label) => Path.Combine(Path.GetTempPath(), "tutor-v1371-" + label + "-" + Guid.NewGuid().ToString("N") + ".json");
        private static string[] Items(string[] items) => items ?? Array.Empty<string>();
        private static string Item(string[] items, string prefix)
        {
            return Items(items).FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length);
        }
        private static void DeleteFileSuffixes(string path)
        {
            if(string.IsNullOrEmpty(path)) return;
            foreach(string candidate in new[] {path, path + ".tmp", path + ".previous"})
            {
                try { if(File.Exists(candidate)) File.Delete(candidate); } catch { }
            }
        }
        private static Lessons.Pack Pack(string id, string title, params Lessons.Step[] steps)
        {
            return new Lessons.Pack {id = id, title = title, requires = "", steps = steps};
        }
        private static Lessons.Step Exists(string text, string target, string hint = "")
        {
            return new Lessons.Step {text = text, target = target, kind = "exists", hint = hint};
        }
        private static Lessons.Step Review(string text, string hint = "")
        {
            return new Lessons.Step {text = text, kind = "reviewCheckpoint", hint = hint};
        }

        [Test]
        public void TemporaryLessonIsActiveEverywherePersistsAcrossReloadAndReturnsToPriorSelection()
        {
            string dev = NewDev("temp");
            string devB = NewDev("tempb");
            string oldTrust = TutorAutomation.TrustPathOverride;
            string trustFile = NewTrustPath("temp");
            string profileA = null, profileB = null, tempA = null, tempB = null;
            var target = new GameObject("V1371TemporaryTarget");
            try
            {
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = trustFile;
                var trust = TutorAutomation.EnableTrust(dev);
                Lessons.UseDeveloper(dev);
                profileA = Lessons.ActiveDeveloperStorage;
                tempA = Lessons.ActiveTemporaryStorage;
                Lessons.Select("trigger-zone");
                int priorIndex = Lessons.ProgressFor(Lessons.FindPack("trigger-zone")).index;

                string tempId = "v1371-dynamic-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var pack = Pack(tempId, "Dynamic third-person movement",
                    Exists("Confirm the practice target exists.", target.name, "PRIVATE_TEMP_HINT_ONE"),
                    Review("Explain how the controller turns input into movement.", "PRIVATE_TEMP_HINT_TWO"),
                    Exists("Confirm the practice target still exists.", target.name),
                    new Lessons.Step {text = "Check the movement input action is configured.", kind = "inputAction", target = "PlayerInput", property = "Move", value = "Vector2", hint = "PRIVATE_TEMP_HINT_THREE"},
                    new Lessons.Step {text = "Confirm the camera follows the player.", kind = "exists", target = target.name},
                    Review("Summarize why movement stays responsive."));
                Assert.AreEqual(tempId, Lessons.SetTemporary(pack));
                Assert.IsTrue(Lessons.TemporaryActive);
                Assert.IsTrue(File.Exists(tempA), "Temporary lesson should be saved in bounded profile storage.");
                CollectionAssert.DoesNotContain(Lessons.Catalog(), tempId + " 0/6");

                var current = Lessons.Current();
                Assert.AreEqual(tempId, Item(current.items, "id="));
                Assert.IsTrue(current.items.Contains("id=" + tempId));
                Assert.IsTrue(current.items.Contains("title=Dynamic third-person movement"));
                Assert.IsTrue(current.items.Contains("selected=true"));
                Assert.IsTrue(current.items.Contains("temporary=true"));
                Assert.IsTrue(current.items.Contains("index=0"));
                Assert.IsTrue(current.items.Contains("total=6"));
                Assert.IsTrue(current.items.Contains("kind=exists"));
                Assert.IsTrue(current.items.Contains("step=Confirm the practice target exists."));
                Assert.IsTrue(current.items.Contains("hintAvailable=true"));
                Assert.IsTrue(current.items.Contains("hintRevealed=false"));
                Assert.IsFalse(string.Join("\n", current.items).Contains("PRIVATE_TEMP_HINT"), "Hidden hints must not be exposed before reveal.");

                var view = TutorLearningPanel.Capture();
                Assert.AreEqual(tempId, view.objective == "Dynamic third-person movement" ? tempId : "");
                Assert.AreEqual("Dynamic third-person movement", view.title);
                Assert.AreEqual(pack.steps[0].text, view.instruction);
                Assert.AreEqual(6, view.total);
                Assert.AreEqual(0, view.index);
                Assert.IsTrue(view.temporary);
                Assert.AreEqual("Step 1 of 6", view.progressLabel);
                Assert.IsFalse(string.IsNullOrEmpty(view.feedback));
                Assert.IsFalse(JsonUtility.ToJson(view).Contains("PRIVATE_TEMP_HINT"), "Learning view must not disclose hidden hints.");

                var state = StudyWindow.StateItems();
                Assert.IsTrue(state.Contains("id=" + tempId));
                Assert.IsTrue(state.Contains("title=Dynamic third-person movement"));
                Assert.IsTrue(state.Contains("total=6"));
                Assert.IsTrue(state.Contains("temporary=true"));
                Assert.IsFalse(state.Contains("id=first-object"));

                var bridgeState = LocalBridge.Inspect(new LocalBridge.Request {id = "v1371-window-state", action = "window.state", clientId = trust.clientId, trustKey = trust.trustKey});
                Assert.AreEqual("OK", bridgeState.status, bridgeState.detail);
                Assert.IsTrue(bridgeState.items.Contains("id=" + tempId));
                Assert.IsTrue(bridgeState.items.Contains("total=6"));
                Assert.IsFalse(bridgeState.items.Contains("id=first-object"));

                var progress = Lessons.ProgressFor(pack);
                progress.index = 1;
                progress.hint = true;
                Lessons.SaveProgress();
                Lessons.Reload();
                Assert.IsTrue(Lessons.TemporaryActive, "Temporary lesson must survive reload / domain reload.");
                current = Lessons.Current();
                Assert.IsTrue(current.items.Contains("id=" + tempId));
                Assert.IsTrue(current.items.Contains("index=1"));
                Assert.IsTrue(current.items.Contains("hintRevealed=true"));
                Assert.IsTrue(current.items.Contains("kind=reviewCheckpoint"));
                Assert.IsTrue(current.items.Contains("total=6"));
                Assert.IsTrue(current.items.Contains("hint=PRIVATE_TEMP_HINT_TWO"));

                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 1));
                Assert.IsTrue(Lessons.ConfirmationPending);
                Lessons.Reload();
                Assert.IsFalse(Lessons.ConfirmationPending, "Reload must clear stale confirmations.");
                Assert.IsFalse(Lessons.ConfirmPendingReview());
                Assert.AreEqual(1, Lessons.ProgressFor(pack).index);

                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 1));
                Assert.IsTrue(Lessons.ConfirmPendingReview());
                Assert.AreEqual(2, Lessons.ProgressFor(pack).index);
                Lessons.Reload();
                current = Lessons.Current();
                Assert.IsTrue(current.items.Contains("id=" + tempId));
                Assert.IsTrue(current.items.Contains("index=2"));
                Assert.IsTrue(current.items.Contains("kind=exists"));

                // Profile isolation: profile B sees no A state and can persist a different lesson with the same id.
                Lessons.UseDeveloper(devB);
                profileB = Lessons.ActiveDeveloperStorage;
                tempB = Lessons.ActiveTemporaryStorage;
                Assert.IsFalse(Lessons.TemporaryActive);
                Assert.AreNotEqual(tempA, tempB);
                Assert.IsTrue(Lessons.Current().items.Contains("id=none"));
                Assert.AreEqual("no-lesson", TutorLearningPanel.Capture().status);
                Assert.IsFalse(JsonUtility.ToJson(TutorLearningPanel.Capture()).Contains("Dynamic third-person movement"));
                Assert.IsTrue(StudyWindow.StateItems().Contains("id=none"));

                var packB = Pack(tempId, "Other profile lesson",
                    Review("Review this other profile lesson."),
                    Exists("Other step", target.name));
                Assert.AreEqual(tempId, Lessons.SetTemporary(packB));
                Assert.IsTrue(Lessons.Current().items.Contains("title=Other profile lesson"));
                Assert.IsTrue(Lessons.Current().items.Contains("total=2"));
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(packB, 0));
                Assert.IsTrue(Lessons.ConfirmationPending);
                Lessons.UseDeveloper(dev);
                Assert.IsFalse(Lessons.ConfirmationPending, "Switching profiles must clear a pending confirmation.");
                Assert.IsFalse(Lessons.ConfirmPendingReview(), "A stale confirmation must never advance another profile.");
                Assert.IsTrue(Lessons.Current().items.Contains("title=Dynamic third-person movement"));
                Assert.IsTrue(Lessons.Current().items.Contains("index=2"));
                Assert.IsTrue(Lessons.Current().items.Contains("total=6"));
                Lessons.UseDeveloper(devB);
                Assert.AreEqual(0, Lessons.ProgressFor(packB).index, "Stale confirmation must not advance profile B.");

                // Explicit clear removes only the active profile temporary lesson and returns to previous selection.
                Lessons.UseDeveloper(dev);
                Assert.IsTrue(Lessons.TemporaryActive);
                Lessons.ClearTemporary();
                Assert.IsFalse(Lessons.TemporaryActive);
                Assert.IsFalse(File.Exists(tempA));
                Assert.IsFalse(File.Exists(tempA + ".previous"));
                current = Lessons.Current();
                Assert.IsTrue(current.items.Contains("id=trigger-zone"));
                Assert.IsTrue(current.items.Contains("selected=true"));
                Assert.AreEqual(priorIndex, Lessons.ProgressFor(Lessons.FindPack("trigger-zone")).index);
                var clearedView = TutorLearningPanel.Capture();
                Assert.AreEqual("Detect an overlap", clearedView.title);
                Assert.IsFalse(clearedView.temporary);
                Assert.IsTrue(StudyWindow.StateItems().Contains("id=trigger-zone"));

                // Profile B temporary lesson is still isolated and clears independently.
                Lessons.UseDeveloper(devB);
                Assert.IsTrue(Lessons.TemporaryActive);
                Assert.IsTrue(Lessons.Current().items.Contains("title=Other profile lesson"));
                Lessons.ClearTemporary();
                Assert.IsFalse(File.Exists(tempB));
            }
            finally
            {
                try { if(Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation(); } catch { }
                try { Lessons.UseDeveloper(dev); Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(devB); Lessons.ClearTemporary(); } catch { }
                DeleteFileSuffixes(profileA);
                DeleteFileSuffixes(profileB);
                DeleteFileSuffixes(tempA);
                DeleteFileSuffixes(tempB);
                try { Lessons.UseDeveloper(""); } catch { }
                TutorAutomation.ClearAllScopes();
                try { TutorAutomation.RevokeTrust(); } catch { }
                TutorAutomation.TrustPathOverride = oldTrust;
                try { if(File.Exists(trustFile)) File.Delete(trustFile); } catch { }
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void InvalidConflictingAndOversizedTemporaryLessonsAreRejectedWithoutReplacingState()
        {
            string dev = NewDev("invalid");
            string profile = null, tempPath = null;
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                Assert.IsTrue(Lessons.Current().items.Contains("id=none"));

                string id = "v1371-valid-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var valid = Pack(id, "Valid temporary", Exists("Check target", "SomeTarget"));
                Lessons.SetTemporary(valid);
                string saved = File.Exists(tempPath) ? Convert.ToBase64String(File.ReadAllBytes(tempPath)) : null;
                var badDefinitions = new List<Lessons.Pack> {
                    Pack("first-object", "Duplicate built-in", Exists("Check", "SomeTarget")),
                    Pack("none", "Reserved id", Exists("Check", "SomeTarget")),
                    Pack("bad|pipe", "Bad separator", Exists("Check", "SomeTarget")),
                    Pack("bad space", "Bad space", Exists("Check", "SomeTarget")),
                    new Lessons.Pack {id = "v1371-noprereq", title = "Unknown prerequisite", requires = "missing-lesson", steps = new[] {Exists("Check", "SomeTarget")}},
                    new Lessons.Pack {id = "v1371-self", title = "Self prerequisite", requires = "v1371-self", steps = new[] {Exists("Check", "SomeTarget")}},
                    new Lessons.Pack {id = "v1371-null-steps", title = "No steps", steps = null},
                    Pack("v1371-bad-kind", "Bad kind", new Lessons.Step {text = "Bad", kind = "not-a-kind", target = "SomeTarget"}),
                    Pack("v1371-bad-target", "Missing target", new Lessons.Step {text = "Bad", kind = "exists", target = ""}),
                    Pack("v1371-bad-property", "Missing property", new Lessons.Step {text = "Bad", kind = "property", target = "SomeTarget", component = "BoxCollider", value = "true"}),
                    Pack("v1371-nan-tolerance", "Bad tolerance", new Lessons.Step {text = "Bad", kind = "position", target = "SomeTarget", tolerance = float.NaN})
                };
                foreach(var bad in badDefinitions)
                    Assert.Throws<InvalidDataException>(() => Lessons.SetTemporary(bad), "Should reject invalid temporary lesson: " + (bad?.id ?? "<null>"));
                Assert.Throws<ArgumentException>(() => Lessons.SetTemporary(null));
                Assert.Throws<ArgumentException>(() => Lessons.SetTemporary(Pack("v1371-oversize-" + Guid.NewGuid().ToString("N").Substring(0, 4), "Huge", Exists(new string('x', 140000), "SomeTarget"))));

                Assert.IsTrue(Lessons.TemporaryActive);
                Assert.IsTrue(Lessons.Current().items.Contains("id=" + id));
                Assert.IsTrue(Lessons.Current().items.Contains("total=1"));
                Assert.AreEqual(saved, File.Exists(tempPath) ? Convert.ToBase64String(File.ReadAllBytes(tempPath)) : null,
                    "Rejected definitions must not replace persisted temporary state.");

                Lessons.ClearTemporary();
                Assert.IsFalse(Lessons.TemporaryActive);
                Assert.IsTrue(Lessons.Current().items.Contains("id=none"));
            }
            finally
            {
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
            }
        }

        [Test]
        public void NoLessonStateIsFriendlyAndLibraryPreservesPreviousProgress()
        {
            string dev = NewDev("none");
            string profile = null, tempPath = null;
            string oldLedger = TutorAttemptLedger.StorePathOverride;
            string ledger = Path.Combine(Path.GetTempPath(), "tutor-v1371-ledger-" + Guid.NewGuid().ToString("N") + ".json");
            TutorAttemptLedger.StorePathOverride = ledger;
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                var current = Lessons.Current();
                Assert.IsTrue(current.items.Contains("id=none"));
                Assert.IsTrue(current.items.Contains("selected=false"));
                Assert.IsTrue(current.items.Contains("total=0"));
                Assert.IsFalse(current.items.Contains("id=first-object"));

                var view = TutorLearningPanel.Capture();
                Assert.AreEqual("no-lesson", view.status);
                Assert.AreEqual("No lesson active yet", view.objective);
                Assert.IsTrue(view.objective != "Build a checkpoint");
                Assert.IsFalse(string.IsNullOrEmpty(view.feedback));
                Assert.AreEqual(0, view.total);
                Assert.IsFalse(view.complete);
                Assert.IsFalse(view.temporary);
                Assert.AreEqual("en", view.language);
                Assert.IsTrue(StudyWindow.StateItems().Contains("id=none"));
                var ctx = TutorContext.Capture(null, null, "learner-none");
                Assert.IsTrue(ctx.items.Any(x => x.StartsWith("lesson.current.id=none", StringComparison.Ordinal)) ||
                    ctx.sections.First(s => s.name == "lesson").facts.Contains("current.id=none"));
                var lessonFacts = ctx.sections.First(s => s.name == "lesson").facts;
                Assert.IsFalse(lessonFacts.Any(x => x.Contains("first-object")));
                Assert.IsTrue(lessonFacts.Contains("current.id=none"));
                var plan = TutorAdaptiveTeaching.Create(null, -1, "teaching", 2);
                Assert.AreEqual("none", plan.lesson);
                Assert.AreEqual("no-lesson", plan.classification);
                Assert.IsTrue(plan.readOnly && !plan.automaticProgressMutation);

                var library = Lessons.Library();
                Assert.IsTrue(library.Length >= 2);
                Assert.IsTrue(library.All(x => !x.selected));
                Assert.AreEqual("Not started", library.First(x => x.id == "first-object").progress);

                Lessons.Select("first-object");
                var firstProgress = Lessons.ProgressFor(Lessons.FindPack("first-object"));
                firstProgress.index = 1;
                Lessons.SaveProgress();
                Lessons.Reload();
                current = Lessons.Current();
                Assert.IsTrue(current.items.Contains("id=first-object"), "Explicit selection should survive reload.");
                Assert.IsTrue(current.items.Contains("index=1"));
                var after = TutorLearningPanel.Capture();
                Assert.AreEqual("Build a checkpoint", after.title);
                Assert.AreEqual(1, after.index);
                var selectedItem = Lessons.Library().First(x => x.id == "first-object");
                Assert.IsTrue(selectedItem.selected);
                Assert.AreEqual("In progress - step 2 of 3", selectedItem.progress);
                Assert.IsFalse(Lessons.TemporaryActive);
            }
            finally
            {
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                DeleteFileSuffixes(ledger);
                TutorAttemptLedger.StorePathOverride = oldLedger;
            }
        }

        [Test]
        public void ReviewConfirmationAndSelectionClearOrRejectStaleTemporaryState()
        {
            string dev = NewDev("stale");
            string profile = null, tempPath = null;
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                Lessons.Select("trigger-zone");
                string id = "v1371-review-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var pack = Pack(id, "Review temporary", Review("Review one."), Review("Review two."), Exists("Done", "SomeTarget"));
                Lessons.SetTemporary(pack);
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 0));
                Assert.IsFalse(Lessons.RequestReviewCheckpointConfirmation(Lessons.FindPack("first-object"), 0), "Inactive lessons cannot open confirmation.");

                // A different active step invalidates stale confirmation.
                Lessons.ProgressFor(pack).index = 1;
                Assert.IsFalse(Lessons.ConfirmPendingReview());
                Assert.IsFalse(Lessons.ConfirmationPending);
                Assert.AreEqual(1, Lessons.ProgressFor(pack).index);

                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 1));
                var progress = Lessons.ProgressFor(pack);
                progress.index = 0;
                Assert.IsFalse(Lessons.ConfirmPendingReview(), "Index drift must reject stale confirmation.");
                Assert.IsFalse(Lessons.ConfirmationPending);
                Assert.AreEqual(0, Lessons.ProgressFor(pack).index);

                // Selecting a regular lesson deactivates the temporary lesson safely.
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 0));
                Lessons.Select("first-object");
                Assert.IsFalse(Lessons.TemporaryActive);
                Assert.IsFalse(Lessons.ConfirmationPending);
                Assert.IsFalse(File.Exists(tempPath));
                Assert.IsTrue(Lessons.Current().items.Contains("id=first-object"));
                Assert.IsFalse(Lessons.ConfirmPendingReview());
            }
            finally
            {
                try { if(Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
            }
        }

        [Test]
        public void LearningLanguageAutoRtlSettingsSummaryAndSetupFlowStayHumanReadableAndTruthful()
        {
            string dev = NewDev("rtl");
            string oldTrust = TutorAutomation.TrustPathOverride;
            string trustFile = NewTrustPath("rtl");
            string profile = null, tempPath = null;
            bool oldCompact = TutorLearningPanel.CompactMode, oldContrast = TutorLearningPanel.HighContrast, oldLarge = TutorLearningPanel.LargeText;
            int oldScale = TutorLearningPanel.TextScalePercent, oldDirection = TutorLearningPanel.RightToLeftOverride;
            var checkpoint = new GameObject("Checkpoint");
            try
            {
                TutorLearningPanel.ResetUiPreferences();
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                var hebrew = Pack("v1371-hebrew-" + Guid.NewGuid().ToString("N").Substring(0, 6), "בחר Checkpoint",
                    new Lessons.Step {text = "בחר את Checkpoint והגדר BoxCollider.", kind = "exists", target = "Checkpoint"});
                Lessons.SetTemporary(hebrew);
                var hebrewView = TutorLearningPanel.Capture();
                Assert.AreEqual("he", hebrewView.language);
                Assert.IsTrue(hebrewView.rightToLeft, "Hebrew lesson text should automatically enable RTL layout.");
                var plan = AccessibilityText.Plan(hebrewView.instruction, hebrewView.rightToLeft);
                StringAssert.Contains(AccessibilityText.LeftToRightIsolate + "Checkpoint" + AccessibilityText.PopDirectionalIsolate, plan.Text);
                StringAssert.Contains(AccessibilityText.LeftToRightIsolate + "BoxCollider" + AccessibilityText.PopDirectionalIsolate, plan.Text);

                TutorLearningPanel.RightToLeftOverride = TutorLearningPanel.DirectionLeftToRight;
                Assert.IsFalse(TutorLearningPanel.Capture().rightToLeft, "Manual left-to-right override must be respected.");
                TutorLearningPanel.RightToLeftOverride = TutorLearningPanel.DirectionAuto;
                Assert.IsTrue(TutorLearningPanel.Capture().rightToLeft);

                Assert.AreEqual("he", TutorLearningPanel.Capture().language);
                Lessons.ClearTemporary();
                var english = Pack("v1371-english-" + Guid.NewGuid().ToString("N").Substring(0, 6), "Create Checkpoint",
                    Exists("Create Checkpoint.", "Checkpoint", "Use a cube."));
                Lessons.SetTemporary(english);
                Assert.IsFalse(TutorLearningPanel.Capture().rightToLeft);
                Assert.AreEqual("en", TutorLearningPanel.Capture().language);
                TutorLearningPanel.RightToLeftOverride = TutorLearningPanel.DirectionRightToLeft;
                Assert.IsTrue(TutorLearningPanel.Capture().rightToLeft, "Manual right-to-left override must be respected.");

                TutorLearningPanel.ResetUiPreferences();
                var view = TutorLearningPanel.Capture();
                Assert.AreEqual("verified-hint-available", view.status);
                Assert.AreEqual("verified", view.implementation);
                Assert.AreEqual("not-assessed", view.knowledge);
                Assert.IsFalse(string.IsNullOrEmpty(view.feedback));
                Assert.IsFalse(view.feedback.Contains("implementation="));
                Assert.IsFalse(view.feedback.Contains("knowledge="));
                Assert.IsFalse(view.items.Any(x => x.StartsWith("view.status=needs-work |", StringComparison.Ordinal)));
                Assert.IsFalse(view.items.Any(x => x.Contains("implementation=needs-work | knowledge=")));

                string settingsSummary = string.Join("\n", TutorHub.SettingsSummary());
                StringAssert.Contains("Reading direction:", settingsSummary);
                StringAssert.Contains("Privacy:", settingsSummary);
                StringAssert.DoesNotContain("showEvidenceSummary=", settingsSummary);
                StringAssert.DoesNotContain("trustStorage=", settingsSummary);
                string settingsSnapshot = string.Join("\n", TutorHub.SettingsSnapshot());
                StringAssert.Contains("showEvidenceSummary=", SettingsSnapshotLine(settingsSnapshot, "showEvidenceSummary="));
                StringAssert.Contains("secretsDisplayed=false", settingsSnapshot);

                // Connection health distinguishes bridge readiness from actual AI activity and never prints secrets.
                TutorAutomation.TrustPathOverride = trustFile;
                var trust = TutorAutomation.EnableTrust(dev);
                string[] health = TutorHub.ConnectionHealth();
                Assert.IsTrue(health.Any(x => x.StartsWith("Unity bridge:", StringComparison.Ordinal)));
                Assert.IsTrue(health.Any(x => x.StartsWith("Local authorization:", StringComparison.Ordinal)));
                Assert.IsTrue(health.Any(x => x.StartsWith("Assistant activity:", StringComparison.Ordinal)));
                Assert.IsTrue(health.Any(x => x.Contains("cannot detect whether an external AI client is open", StringComparison.Ordinal)));
                string healthText = string.Join("\n", health);
                Assert.IsFalse(healthText.Contains(trust.trustKey));
                Assert.IsFalse(healthText.Contains("trustKey="));
                Assert.IsFalse(healthText.Contains(LocalBridge.ProjectPath));

                Assert.AreEqual(9, TutorHub.SupportedClients.Length);
                Assert.AreEqual("Claude Desktop", TutorHub.ClientDisplayName("claude-desktop"));
                StringAssert.Contains("generic-stdio", TutorHub.ClientInstructions("unknown-client"));
                StringAssert.Contains("local file bridge", TutorHub.ClientInstructions("unknown-client"));
                Assert.IsFalse(TutorHub.TryClientSetupPreview("unknown-client", out string unsupportedPreview, out string unsupportedError));
                Assert.AreEqual("", unsupportedPreview);
                StringAssert.Contains("no built-in setup template", unsupportedError);
                StringAssert.Contains("generic-stdio", unsupportedError);

                var env = TutorEnvironment.Capture();
                if(env.nodeFound && env.nodeVersionSupported && env.mcpScriptExists)
                {
                    Assert.IsTrue(TutorHub.TryClientSetupPreview("vscode", out string preview, out string previewError), previewError);
                    StringAssert.Contains("tutor-mcp.mjs", preview);
                    StringAssert.Contains("tutor-study", preview);
                    Assert.IsFalse(preview.Contains(trust.trustKey));
                }
                else
                {
                    Assert.IsFalse(TutorHub.TryClientSetupPreview("vscode", out _, out string previewError));
                    StringAssert.Contains("fallback", previewError);
                }

                var connectionState = string.Join("\n", TutorConnectionWindow.StateItems());
                StringAssert.DoesNotContain("trustKey=", connectionState);
                StringAssert.DoesNotContain("trustKeyExposed", connectionState);
                var onboardingState = string.Join("\n", TutorOnboardingWindow.StateItems());
                StringAssert.DoesNotContain("--print-config", onboardingState);
                StringAssert.DoesNotContain("trustKey", onboardingState);
                var settingsState = string.Join("\n", TutorSettingsWindow.StateItems());
                StringAssert.DoesNotContain("trustStorage=", settingsState);
                StringAssert.Contains("Reading direction:", settingsState);
            }
            finally
            {
                try { if(Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                TutorAutomation.ClearAllScopes();
                try { TutorAutomation.RevokeTrust(); } catch { }
                TutorAutomation.TrustPathOverride = oldTrust;
                try { if(File.Exists(trustFile)) File.Delete(trustFile); } catch { }
                TutorLearningPanel.CompactMode = oldCompact;
                TutorLearningPanel.HighContrast = oldContrast;
                TutorLearningPanel.TextScalePercent = oldScale;
                if(oldLarge) TutorLearningPanel.LargeText = true;
                TutorLearningPanel.RightToLeftOverride = oldDirection;
                UnityEngine.Object.DestroyImmediate(checkpoint);
            }
        }

        private static string SettingsSnapshotLine(string snapshot, string prefix)
        {
            return snapshot.Split('\n').FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal)) ?? "";
        }
    }
}
