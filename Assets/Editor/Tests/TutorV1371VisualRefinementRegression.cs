using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace TutorStudy.Tests
{
    public sealed class TutorV1371VisualRefinementRegression
    {
        private static string NewDev(string label) => "v1371r-" + label + "-" + Guid.NewGuid().ToString("N");
        private static Lessons.Pack Pack(string id, string title, params Lessons.Step[] steps)
            => new Lessons.Pack {id = id, title = title, requires = "", steps = steps};
        private static Lessons.Step Exists(string text, string target, string hint = "")
            => new Lessons.Step {text = text, target = target, kind = "exists", hint = hint};
        private static Lessons.Step Review(string text, string hint = "")
            => new Lessons.Step {text = text, kind = "reviewCheckpoint", hint = hint};
        private static void DeleteFileSuffixes(string path)
        {
            if(string.IsNullOrEmpty(path)) return;
            foreach(string candidate in new[] {path, path + ".tmp", path + ".previous"})
            {
                try { if(File.Exists(candidate)) File.Delete(candidate); } catch { }
            }
        }

        [Test]
        public void NormalThemeIsNeutralAndRoutineStatusHasNoInfoBoxWording()
        {
            var dark = AccessibilityTheme.Resolve(true, false);
            var light = AccessibilityTheme.Resolve(false, false);
            Assert.AreEqual(dark.Accent.R, dark.Accent.G);
            Assert.AreEqual(dark.Accent.G, dark.Accent.B);
            Assert.AreEqual(dark.FocusRing.R, dark.FocusRing.G);
            Assert.AreEqual(dark.FocusRing.G, dark.FocusRing.B);
            Assert.AreEqual(light.Accent.R, light.Accent.G);
            Assert.AreEqual(light.Accent.G, light.Accent.B);
            Assert.AreEqual(light.FocusRing.R, light.FocusRing.G);
            Assert.AreEqual(light.FocusRing.G, light.FocusRing.B);

            var info = AccessibleStatus.Create(AccessibilityTone.Info, "An automated check is running.");
            string infoText = AccessibilityStatusPresentation.Text(info);
            Assert.AreEqual("•  An automated check is running.", infoText);
            StringAssert.DoesNotContain("Info", infoText);
            Assert.AreEqual("✓", AccessibilityStatusPresentation.Glyph(AccessibleStatus.Create(AccessibilityTone.Success, "Done")));
            Assert.AreEqual("!", AccessibilityStatusPresentation.Glyph(AccessibleStatus.Create(AccessibilityTone.Warning, "Careful")));
            Assert.AreEqual("×", AccessibilityStatusPresentation.Glyph(AccessibleStatus.Create(AccessibilityTone.Error, "Failed")));
            Assert.AreNotEqual(AccessibilityStatusPresentation.Glyph(info), AccessibilityStatusPresentation.Glyph(AccessibleStatus.Create(AccessibilityTone.Error, "Failed")));
            Assert.IsTrue(info.DisplayText.Contains(info.Symbol) && info.DisplayText.Contains(info.Label), "Diagnostic status model remains intact.");
        }

        [Test]
        public void InputModalityStartsPointerAndShowsKeyboardFocusOnlyAfterNavigationKeysPerModel()
        {
            var first = new InputModalityModel();
            var second = new InputModalityModel();
            Assert.AreEqual(AccessibilityInputModality.Pointer, first.Modality);
            Assert.IsFalse(first.ShowKeyboardFocus);
            Assert.IsFalse(first.ShouldDrawFocus(true, true), "Default mouse/pointer render must not show a focus ring.");
            Assert.IsFalse(first.ShouldDrawFocus(true, false));

            first.ObserveKeyboardNavigation();
            Assert.AreEqual(AccessibilityInputModality.Keyboard, first.Modality);
            Assert.IsTrue(first.ShouldDrawFocus(true, true));
            Assert.IsFalse(first.ShouldDrawFocus(true, false), "Disabled controls cannot draw focus.");
            Assert.IsFalse(first.ShouldDrawFocus(false, true));
            Assert.AreEqual(AccessibilityInputModality.Pointer, second.Modality, "Modality is tracked independently per window model.");
            Assert.IsFalse(second.ShowKeyboardFocus);

            first.ObservePointer();
            Assert.AreEqual(AccessibilityInputModality.Pointer, first.Modality);
            Assert.IsFalse(first.ShouldDrawFocus(true, true), "Mouse interaction hides keyboard focus again.");

            var windowA = new TutorAccessibilitySession();
            var windowB = new TutorAccessibilitySession();
            Assert.AreEqual(AccessibilityInputModality.Pointer, windowA.InputModality);
            Assert.AreEqual(AccessibilityInputModality.Pointer, windowB.InputModality);
            Assert.IsFalse(windowA.IsKeyboardNavigation);
            Assert.IsFalse(windowB.IsKeyboardNavigation);
        }

        [Test]
        public void LessonDetailsStartCollapsedAndResetWhenLessonOrStepChanges()
        {
            var details = new LessonDetailsState();
            Assert.IsFalse(details.Expanded);
            Assert.IsTrue(details.Sync("lesson-a", 0));
            Assert.IsFalse(details.Expanded);
            Assert.IsTrue(details.Toggle());
            Assert.IsTrue(details.Expanded);
            Assert.IsFalse(details.Sync("lesson-a", 0), "Same step keeps an intentional expansion.");
            Assert.IsTrue(details.Expanded);
            Assert.IsTrue(details.Sync("lesson-a", 1));
            Assert.IsFalse(details.Expanded, "Changing step collapses technical details.");
            Assert.IsTrue(details.Toggle());
            Assert.IsTrue(details.Expanded);
            Assert.IsTrue(details.Sync("lesson-b", 1));
            Assert.IsFalse(details.Expanded, "Changing lesson collapses technical details.");
            Assert.IsTrue(details.Toggle());
            details.Reset();
            Assert.IsFalse(details.Expanded);
            Assert.IsNull(details.StepKey);
        }

        [Test]
        public void LessonGuidanceUsesPlainNextActionsAndNeutralReviewWording()
        {
            var addComponent = new Lessons.Step {text = "Give the camera a Camera component.", target = "Main Camera", component = "Camera", kind = "component"};
            Assert.AreEqual("Add a Camera to Main Camera.", TutorLearningPanel.NextAction(addComponent, new Lessons.Check {passed = false, detail = "Missing Camera"}));
            Assert.AreEqual("Add a Camera to Main Camera.", TutorLearningPanel.Feedback(addComponent, new Lessons.Check {passed = false, detail = "Missing Camera"}));

            var controller = new Lessons.Step {text = "Add movement.", target = "Player", component = "CharacterController", kind = "component"};
            Assert.AreEqual("Add a CharacterController to Player.", TutorLearningPanel.NextAction(controller, new Lessons.Check {passed = false, detail = "Missing CharacterController"}));
            Assert.AreEqual("Ready to continue.", TutorLearningPanel.NextAction(controller, new Lessons.Check {passed = true}));
            Assert.AreEqual("Ready to continue.", TutorLearningPanel.Feedback(controller, new Lessons.Check {passed = true}));
            Assert.AreEqual("Add Player to the scene.", TutorLearningPanel.NextAction(controller, new Lessons.Check {passed = false, detail = "No matching scene object."}));
            Assert.AreEqual("Keep one object named Player.", TutorLearningPanel.NextAction(controller, new Lessons.Check {passed = false, detail = "More than one match. Use a full hierarchy path."}));

            var movement = Pack("movement", "Dynamic Third-Person Movement", Review("Code review: explain camera-relative movement."));
            Assert.AreEqual("Explain how your movement works to your AI tutor.", TutorLearningPanel.ReviewInstruction(movement, movement.steps[0]));
            var general = Pack("general", "Checkpoint basics", Review("Explain your work."));
            Assert.AreEqual("Explain your work to your AI tutor.", TutorLearningPanel.ReviewInstruction(general, general.steps[0]));
            Assert.AreEqual("After the review, continue.", TutorLearningPanel.Feedback(movement.steps[0], new Lessons.Check {passed = false}));
            Assert.AreEqual("Review complete.", TutorLearningPanel.Feedback(movement.steps[0], new Lessons.Check {passed = true}));
            string feedback = TutorLearningPanel.Feedback(movement.steps[0], new Lessons.Check {passed = false});
            StringAssert.DoesNotContain("Info:", feedback);
            StringAssert.DoesNotContain("tutor reviewed", feedback, "UI copy must not imply automated tutor verification.");
        }

        [Test]
        public void ClosingTemporaryLessonRequiresExplicitConfirmationAndLeavesReviewGuardIntact()
        {
            string dev = NewDev("close");
            string profile = null, tempPath = null;
            string oldDev = Lessons.ActiveDeveloper;
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                var pack = Pack("temp-close-" + Guid.NewGuid().ToString("N").Substring(0, 8), "Temporary practice",
                    Review("Explain how the movement works.", "Hidden review hint"),
                    Exists("Confirm the target exists.", "TempCloseTarget"));
                Lessons.SetTemporary(pack);
                Assert.IsTrue(Lessons.TemporaryActive);
                Assert.IsFalse(Lessons.CloseConfirmationPending);

                Assert.IsTrue(Lessons.RequestCloseTemporary());
                Assert.IsTrue(Lessons.CloseConfirmationPending);
                Assert.IsTrue(Lessons.TemporaryActive, "Requesting close must not terminate the lesson immediately.");
                Assert.IsTrue(Lessons.CancelCloseTemporary());
                Assert.IsFalse(Lessons.CloseConfirmationPending);
                Assert.IsTrue(Lessons.TemporaryActive, "Cancelling close keeps the temporary lesson active.");

                Assert.IsTrue(Lessons.RequestCloseTemporary());
                Assert.IsTrue(Lessons.CancelPendingUi());
                Assert.IsTrue(Lessons.TemporaryActive);

                Assert.IsTrue(Lessons.RequestCloseTemporary());
                Assert.IsTrue(Lessons.ConfirmCloseTemporary());
                Assert.IsFalse(Lessons.TemporaryActive, "Confirmed close removes the temporary lesson.");
                Assert.IsFalse(Lessons.CloseConfirmationPending);
                Assert.IsFalse(File.Exists(tempPath));

                var reviewPack = Pack("temp-review-" + Guid.NewGuid().ToString("N").Substring(0, 8), "Temporary review",
                    Review("Explain your work.", "PRIVATE_REVIEW_HINT"));
                Lessons.SetTemporary(reviewPack);
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation());
                Assert.IsTrue(Lessons.ConfirmationPending);
                Assert.IsFalse(Lessons.ConfirmCloseTemporary(), "Closing must not work without an explicit close request.");
                Assert.IsTrue(Lessons.ConfirmationPending, "An unrelated close call must not silently consume review confirmation.");
                Assert.AreEqual(0, Lessons.ProgressFor(reviewPack).index, "Review must not advance automatically.");
                Assert.IsFalse(Lessons.ProgressFor(reviewPack).hint);
                Assert.IsTrue(Lessons.CancelPendingConfirmation());
                Assert.IsFalse(Lessons.ConfirmationPending);

                Assert.IsTrue(Lessons.RequestCloseTemporary());
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(), "Requesting review confirmation replaces a pending close prompt safely.");
                Assert.IsFalse(Lessons.CloseConfirmationPending);
                Assert.IsTrue(Lessons.ConfirmationPending);
                Assert.IsTrue(Lessons.CancelPendingConfirmation());
                Assert.IsTrue(Lessons.CancelCloseTemporary() || !Lessons.CloseConfirmationPending);
            }
            finally
            {
                try { Lessons.CancelPendingConfirmation(); } catch { }
                try { Lessons.CancelCloseTemporary(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev == "default" ? "" : oldDev); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
            }
        }
    }
}
