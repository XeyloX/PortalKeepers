using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV136AccessibilityRegression
    {
        [Test]
        public void ScaleContrastRtlLayoutKeyboardAndStatusModelAreDeterministic()
        {
            Assert.AreEqual(100, AccessibilityScale.Normalize(-10));
            Assert.AreEqual(175, AccessibilityScale.Normalize(999));
            Assert.AreEqual(125, AccessibilityScale.Normalize(113));
            Assert.AreEqual(125, AccessibilityScale.Next(100));
            Assert.AreEqual(150, AccessibilityScale.Next(125));
            Assert.AreEqual(175, AccessibilityScale.Next(150));
            Assert.AreEqual(100, AccessibilityScale.Next(175));
            Assert.AreEqual(125, AccessibilityScale.FromLegacyLargeText(true));
            Assert.AreEqual(100, AccessibilityScale.FromLegacyLargeText(false));

            foreach(bool dark in new[] {false, true})
            foreach(bool high in new[] {false, true})
            {
                var p = AccessibilityTheme.Resolve(dark, high);
                double textMinimum = high ? 7.0 : 4.5;
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.Text, p.Background), textMinimum, "text contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.Text, p.Panel), textMinimum, "panel text contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.MutedText, p.Background), textMinimum, "muted contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.ButtonText, p.ButtonBackground), textMinimum, "button contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.SuccessText, p.SuccessBackground), textMinimum, "success contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.WarningText, p.WarningBackground), textMinimum, "warning contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.ErrorText, p.ErrorBackground), textMinimum, "error contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.InfoText, p.InfoBackground), textMinimum, "info contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.Accent, p.Background), high ? 4.5 : 3.0, "accent contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.OnAccent, p.Accent), textMinimum, "on-accent contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.Border, p.Background), high ? 4.5 : 3.0, "border contrast");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(p.FocusRing, p.Background), high ? 4.5 : 3.0, "focus contrast");
                Assert.AreEqual(dark, p.IsDark);
                Assert.AreEqual(high, p.HighContrast);
            }

            var mixed = AccessibilityText.Plan("בחר את Checkpoint והגדר BoxCollider.", true);
            Assert.IsTrue(mixed.HasRtl);
            Assert.AreEqual(AccessibilityTextAlign.Right, mixed.Alignment);
            StringAssert.Contains(AccessibilityText.LeftToRightIsolate + "Checkpoint" + AccessibilityText.PopDirectionalIsolate, mixed.Text);
            StringAssert.Contains(AccessibilityText.LeftToRightIsolate + "BoxCollider" + AccessibilityText.PopDirectionalIsolate, mixed.Text);
            Assert.AreEqual("בחר את Checkpoint והגדר BoxCollider.", AccessibilityText.StripIsolates(mixed.Text));

            var path = AccessibilityText.Plan("Assets/Editor/TutorStudy/Lessons.cs", true);
            Assert.IsTrue(path.CodeLike);
            Assert.AreEqual(AccessibilityTextAlign.Left, path.Alignment);
            Assert.AreEqual("Assets/Editor/TutorStudy/Lessons.cs", path.Text);
            var backtick = AccessibilityText.Plan("שנה את `transform.position` בעורך", true);
            StringAssert.Contains(AccessibilityText.LeftToRightIsolate + "`transform.position`" + AccessibilityText.PopDirectionalIsolate, backtick.Text);
            Assert.AreEqual("שלום עולם", AccessibilityText.Plan("שלום עולם", true).Text);
            Assert.AreEqual(AccessibilityTextAlign.Left, AccessibilityText.Plan("Create Checkpoint", false).Alignment);

            var wide = AccessibilityLayout.ComputeRows(800, new float[] {110, 80, 120, 70});
            Assert.AreEqual(1, wide.Count);
            Assert.AreEqual(4, wide[0].Indices.Length);
            Assert.LessOrEqual(wide[0].Width, 800.01f);
            var narrow = AccessibilityLayout.ComputeRows(260, new float[] {110, 80, 120, 70});
            Assert.AreEqual(4, narrow.Count);
            foreach(var row in narrow)
            {
                Assert.AreEqual(1, row.Indices.Length);
                Assert.LessOrEqual(row.Width, 260.01f);
                Assert.LessOrEqual(row.Widths[0], 260.01f);
            }
            var wrapped = AccessibilityLayout.ComputeRows(360, new float[] {110, 80, 120, 70});
            Assert.AreEqual(2, wrapped.Count);
            foreach(var row in wrapped)
            {
                Assert.LessOrEqual(row.Width, 360.01f);
                float total = row.Widths.Sum() + (row.Indices.Length - 1) * 8f;
                Assert.AreEqual(row.Width, total, 0.01f);
            }
            Assert.IsTrue(AccessibilityLayout.IsNarrow(320));
            Assert.IsFalse(AccessibilityLayout.IsNarrow(600));
            Assert.Greater(AccessibilityLayout.UsableWidth(300), 120f);

            var focus = new KeyboardFocusModel();
            focus.SetItems(new[]
            {
                new FocusItem {Id = "first", Label = "First", Enabled = true},
                new FocusItem {Id = "second", Label = "Second", Enabled = false},
                new FocusItem {Id = "third", Label = "Third", Enabled = true},
                new FocusItem {Id = "fourth", Label = "Fourth", Enabled = true}
            });
            Assert.AreEqual("first", focus.FocusedId);
            Assert.AreEqual("third", focus.Move(FocusMove.Next), "Tab must skip disabled controls");
            Assert.AreEqual("fourth", focus.Move(FocusMove.Next));
            Assert.AreEqual("first", focus.Move(FocusMove.Next));
            Assert.AreEqual("fourth", focus.Move(FocusMove.Previous));
            Assert.AreEqual("fourth", focus.Move(FocusMove.Last));
            Assert.AreEqual("first", focus.Move(FocusMove.First));
            Assert.IsFalse(focus.Focus("second"));
            Assert.AreEqual("first", focus.FocusedId);
            Assert.IsTrue(focus.Focus("third"));
            Assert.IsTrue(focus.Activate(out string activated));
            Assert.AreEqual("third", activated);
            focus.SetItems(new[]
            {
                new FocusItem {Id = "first", Label = "First", Enabled = true},
                new FocusItem {Id = "fourth", Label = "Fourth", Enabled = true}
            });
            Assert.AreEqual("fourth", focus.FocusedId, "Removed focus normalizes to the nearest enabled item.");
            focus.SetItems(Array.Empty<FocusItem>());
            Assert.IsNull(focus.FocusedId);
            Assert.IsFalse(focus.Activate(out activated));
            Assert.IsNull(focus.Move(FocusMove.Next));

            var confirmation = new ConfirmationModel();
            Assert.IsTrue(confirmation.Request("review|0", "Confirm review"));
            Assert.IsTrue(confirmation.Pending);
            Assert.IsFalse(confirmation.Confirm("wrong"));
            Assert.IsTrue(confirmation.Pending);
            Assert.IsTrue(confirmation.Cancel());
            Assert.IsFalse(confirmation.Pending);
            StringAssert.Contains("unchanged", confirmation.LastNotice);
            Assert.IsFalse(confirmation.Confirm("review|0"));
            Assert.IsTrue(confirmation.Request("review|0", "Confirm review"));
            Assert.IsTrue(confirmation.Confirm("review|0"));
            Assert.IsFalse(confirmation.Pending);
            StringAssert.Contains("applied", confirmation.LastNotice);

            var success = AccessibleStatus.Create(AccessibilityTone.Success, "done");
            var error = AccessibleStatus.Create(AccessibilityTone.Error, "failed");
            Assert.IsTrue(success.DisplayText.Contains(success.Symbol) && success.DisplayText.Contains(success.Label));
            Assert.IsTrue(error.DisplayText.Contains(error.Symbol) && error.DisplayText.Contains(error.Label));
            Assert.AreNotEqual(success.Symbol, error.Symbol, "Status must not rely on color alone.");
            Assert.AreNotEqual(success.Label, error.Label);
        }

        [Test]
        public void TextScalePreferencesRemainBackwardCompatibleAndCaptureIsReadOnly()
        {
            bool oldCompact = TutorLearningPanel.CompactMode, oldLarge = TutorLearningPanel.LargeText;
            bool oldContrast = TutorLearningPanel.HighContrast, oldRtl = TutorLearningPanel.RightToLeft;
            int oldScale = TutorLearningPanel.TextScalePercent;
            string dev = "v136-prefs-" + Guid.NewGuid().ToString("N");
            string profile = null;
            try
            {
                TutorLearningPanel.ResetUiPreferences();
                Assert.IsFalse(TutorLearningPanel.LargeText);
                Assert.AreEqual(100, TutorLearningPanel.TextScalePercent);
                Assert.AreEqual(100, TutorLearningPanel.Capture().textScale);

                TutorLearningPanel.LargeText = true;
                Assert.AreEqual(125, TutorLearningPanel.TextScalePercent);
                Assert.IsTrue(TutorLearningPanel.LargeText);
                TutorLearningPanel.TextScalePercent = 150;
                Assert.IsTrue(TutorLearningPanel.LargeText);
                TutorLearningPanel.TextScalePercent = 175;
                Assert.AreEqual(175, TutorLearningPanel.TextScalePercent);
                TutorLearningPanel.TextScalePercent = 99;
                Assert.AreEqual(100, TutorLearningPanel.TextScalePercent);
                Assert.IsFalse(TutorLearningPanel.LargeText);

                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                TutorLearningPanel.CompactMode = true;
                TutorLearningPanel.HighContrast = true;
                TutorLearningPanel.RightToLeft = true;
                TutorLearningPanel.TextScalePercent = 150;
                Lessons.Select("first-object");
                var pack = Lessons.FindPack("first-object");
                int indexBefore = Lessons.ProgressFor(pack).index;
                bool hintBefore = Lessons.ProgressFor(pack).hint;

                var view = TutorLearningPanel.Capture();
                Assert.AreEqual(150, view.textScale);
                Assert.IsTrue(view.largeText && view.compact && view.highContrast && view.rightToLeft);
                Assert.IsTrue(view.readOnly);
                Assert.IsFalse(view.progressMutation);
                Assert.AreEqual(indexBefore, Lessons.ProgressFor(pack).index);
                Assert.AreEqual(hintBefore, Lessons.ProgressFor(pack).hint);
                StringAssert.Contains("textScale:150", string.Join("\n", view.items));

                TutorLearningPanel.ResetUiPreferences();
                var defaults = TutorLearningPanel.Capture();
                Assert.AreEqual(100, defaults.textScale);
                Assert.IsFalse(defaults.largeText || defaults.compact || defaults.highContrast || defaults.rightToLeft);
            }
            finally
            {
                if(Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation();
                Lessons.ClearTemporary();
                Lessons.UseDeveloper("");
                DeleteProfile(profile);
                TutorLearningPanel.CompactMode = oldCompact;
                TutorLearningPanel.HighContrast = oldContrast;
                TutorLearningPanel.RightToLeft = oldRtl;
                TutorLearningPanel.TextScalePercent = oldScale;
                if(oldLarge) TutorLearningPanel.LargeText = true;
            }
        }

        [Test]
        public void ReviewCheckpointConfirmationIsExplicitAndCancellationPreservesProgress()
        {
            string dev = "v136-confirm-" + Guid.NewGuid().ToString("N");
            string profile = null;
            var pack = new Lessons.Pack
            {
                id = "v136-review-" + Guid.NewGuid().ToString("N"),
                title = "Review checkpoint",
                steps = new[] {new Lessons.Step {kind = "reviewCheckpoint", text = "Explain the result in your own words."}}
            };
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                Lessons.SetTemporary(pack);
                Assert.AreEqual(pack.id, Lessons.FindPack(pack.id).id);
                Assert.IsFalse(Lessons.RequestReviewCheckpointConfirmation(Lessons.Starter()[0], 0), "A regular step cannot open review confirmation.");
                Assert.IsFalse(Lessons.ConfirmationPending);

                var progress = Lessons.ProgressFor(pack);
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 0));
                Assert.IsTrue(Lessons.ConfirmationPending);
                Assert.AreEqual(0, progress.index);
                Assert.IsFalse(progress.hint);

                Assert.IsTrue(Lessons.CancelPendingConfirmation());
                Assert.IsFalse(Lessons.ConfirmationPending);
                StringAssert.Contains("unchanged", Lessons.ConfirmationNotice);
                Assert.AreEqual(0, progress.index, "Cancelling must not advance progress.");
                Assert.IsFalse(progress.hint);
                Assert.IsFalse(Lessons.ConfirmPendingReview());
                Assert.AreEqual(0, progress.index);

                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 0));
                Assert.IsTrue(Lessons.ConfirmPendingReview());
                Assert.IsFalse(Lessons.ConfirmationPending);
                Assert.AreEqual(1, progress.index, "Only explicit confirmation advances the checkpoint.");
                Assert.IsFalse(progress.hint);
                StringAssert.Contains("Confirmed", Lessons.ConfirmationNotice);
                Assert.IsFalse(Lessons.ConfirmPendingReview());
                Assert.AreEqual(1, progress.index);
            }
            finally
            {
                if(Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation();
                Lessons.ClearTemporary();
                Lessons.UseDeveloper("");
                DeleteProfile(profile);
            }
        }

        private static void DeleteProfile(string path)
        {
            if(string.IsNullOrEmpty(path)) return;
            foreach(string candidate in new[] {path, path + ".tmp", path + ".previous"})
            {
                try { if(File.Exists(candidate)) File.Delete(candidate); } catch { }
            }
        }
    }
}
