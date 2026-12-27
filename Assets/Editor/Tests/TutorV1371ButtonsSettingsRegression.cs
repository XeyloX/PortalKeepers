using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV1371ButtonsSettingsRegression
    {
        [Test]
        public void SameWindowSettingsNavigationRetainsPreviousViewAcrossReload()
        {
            var navigation = new StudyNavigationState();
            Assert.AreEqual(StudyView.Lessons, navigation.View);
            Assert.AreEqual("lessons", navigation.ViewName);
            Assert.IsTrue(navigation.IsSelected(StudyView.Lessons));
            Assert.IsFalse(navigation.IsSelected(StudyView.Settings));

            Assert.IsTrue(navigation.Select(StudyView.Review));
            Assert.AreEqual(StudyView.Review, navigation.View);
            Assert.AreEqual("review", navigation.ViewName);
            Assert.IsFalse(navigation.Select(StudyView.Review), "Re-selecting the current view is a no-op.");

            Assert.IsTrue(navigation.Select(StudyView.Settings));
            Assert.AreEqual(StudyView.Settings, navigation.View);
            Assert.AreEqual("settings", navigation.ViewName);
            Assert.AreEqual(StudyView.Review, navigation.ReturnView, "Opening Settings must retain Review as the return target.");
            Assert.AreEqual("Back to Review", navigation.ReturnLabel);
            Assert.IsTrue(navigation.IsSelected(StudyView.Settings));
            Assert.IsFalse(navigation.IsSelected(StudyView.Review));
            Assert.IsFalse(navigation.IsSelected(StudyView.Lessons));

            string persisted = JsonUtility.ToJson(navigation);
            var reloaded = JsonUtility.FromJson<StudyNavigationState>(persisted);
            Assert.AreEqual(StudyView.Settings, reloaded.View, "Settings selection survives domain reload serialization.");
            Assert.AreEqual(StudyView.Review, reloaded.ReturnView);
            Assert.IsTrue(reloaded.ReturnToPrevious());
            Assert.AreEqual(StudyView.Review, reloaded.View);
            Assert.AreEqual("review", reloaded.ViewName);
            Assert.IsFalse(reloaded.ReturnToPrevious());

            Assert.IsTrue(reloaded.Select(StudyView.Lessons));
            Assert.IsTrue(reloaded.Select(StudyView.Settings));
            Assert.AreEqual(StudyView.Lessons, reloaded.ReturnView);
            Assert.AreEqual("Back to Lesson", reloaded.ReturnLabel);
            Assert.IsTrue(reloaded.ReturnToPrevious());
            Assert.AreEqual(StudyView.Lessons, reloaded.View);

            Assert.IsTrue(navigation.Select(StudyView.Lessons));
            Assert.AreEqual(StudyView.Lessons, navigation.View, "Clicking a tab leaves Settings without keeping settingsView active.");
            Assert.IsFalse(navigation.settingsView);
        }

        [Test]
        public void SettingsDrawerStateIsIndependentAndCompatibilityStateIsTruthful()
        {
            var drawer = new TutorSettingsDrawerState {scroll = new Vector2(14f, 320f), showAdvanced = true};
            string serialized = JsonUtility.ToJson(drawer);
            var reloaded = JsonUtility.FromJson<TutorSettingsDrawerState>(serialized);
            Assert.AreEqual(drawer.scroll, reloaded.scroll, "Settings scroll state survives domain reload.");
            Assert.IsTrue(reloaded.showAdvanced);
            var fresh = new TutorSettingsDrawerState();
            Assert.AreEqual(Vector2.zero, fresh.scroll);
            Assert.IsFalse(fresh.showAdvanced);

            string state = string.Join("\n", TutorSettingsWindow.StateItems());
            StringAssert.Contains("window=Tutor Study", state, "Settings is not reported as a second EditorWindow.");
            StringAssert.Contains("view=", state);
            StringAssert.Contains("Reading direction:", state);
            StringAssert.Contains("Privacy:", state);
            StringAssert.DoesNotContain("trustStorage=", state);
            StringAssert.DoesNotContain("trustKey=", state);
        }

        [Test]
        public void TabsAndButtonRowsStayInsideNarrowAndWideAvailableWidths()
        {
            var wide = AccessibilityLayout.ComputeTabs(411f, 3, 6f);
            Assert.AreEqual(1, wide.Count);
            Assert.AreEqual(3, wide[0].Indices.Length);
            Assert.AreEqual(411f, wide[0].Width, 0.01f);
            Assert.AreEqual(wide[0].Widths.Sum() + 6f * 2f, wide[0].Width, 0.01f);
            Assert.AreEqual(wide[0].Widths[0], wide[0].Widths[1], 0.01f);
            Assert.AreEqual(wide[0].Widths[1], wide[0].Widths[2], 0.01f);
            Assert.Greater(wide[0].Widths[0], 56f);

            var tinyTabs = AccessibilityLayout.ComputeTabs(150f, 3, 6f);
            Assert.AreEqual(3, tinyTabs.Count, "Tabs stack instead of squeezing below the usable width.");
            foreach(var row in tinyTabs)
            {
                Assert.AreEqual(1, row.Indices.Length);
                Assert.AreEqual(150f, row.Width, 0.01f);
                Assert.AreEqual(150f, row.Widths[0], 0.01f);
            }

            var wideButtons = AccessibilityLayout.ComputeRows(411f, new[] {520f, 320f, 600f, 180f}, 6f, true);
            foreach(var row in wideButtons)
            {
                Assert.LessOrEqual(row.Width, 411.01f);
                Assert.LessOrEqual(row.Widths.Sum() + (row.Indices.Length - 1) * 6f, 411.01f);
                foreach(float width in row.Widths) Assert.LessOrEqual(width, 411.01f);
            }
            var narrowButtons = AccessibilityLayout.ComputeRows(240f, new[] {100f, 100f, 100f}, 6f, true);
            Assert.AreEqual(3, narrowButtons.Count);
            foreach(var row in narrowButtons)
            {
                Assert.AreEqual(1, row.Indices.Length);
                Assert.AreEqual(240f, row.Width, 0.01f);
                Assert.AreEqual(240f, row.Widths[0], 0.01f);
            }
        }

        [Test]
        public void ButtonVisualsKeepNeutralContrastFocusStatesAndDisabledSemantics()
        {
            foreach(bool dark in new[] {false, true})
            foreach(bool high in new[] {false, true})
            {
                var palette = AccessibilityTheme.Resolve(dark, high);
                double textMinimum = high ? 7.0 : 4.5;
                foreach(var role in new[] {AccessibilityButtonRole.Primary, AccessibilityButtonRole.Secondary, AccessibilityButtonRole.Tab})
                {
                    var normal = AccessibilityButtonVisual.Resolve(palette, role, true, false, false, false);
                    var hover = AccessibilityButtonVisual.Resolve(palette, role, true, false, true, false);
                    var pressed = AccessibilityButtonVisual.Resolve(palette, role, true, false, false, true);
                    var selected = AccessibilityButtonVisual.Resolve(palette, role, true, true, false, false);
                    var disabled = AccessibilityButtonVisual.Resolve(palette, role, false, false, false, false);

                    Assert.AreEqual(palette.ButtonText, normal.Text);
                    Assert.AreEqual(palette.ButtonText, hover.Text);
                    Assert.AreEqual(palette.ButtonText, pressed.Text);
                    Assert.AreNotEqual(normal.Background, hover.Background, "Hover needs a restrained visible state change.");
                    Assert.AreNotEqual(hover.Background, pressed.Background, "Pressed needs a distinct state change.");
                    Assert.IsFalse(normal.SelectedUnderline);
                    Assert.IsTrue(selected.SelectedUnderline);
                    Assert.AreEqual(palette.ButtonDisabledText, disabled.Text);
                    Assert.IsFalse(disabled.SelectedUnderline);
                    Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(normal.Text, normal.Background), textMinimum);
                    Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(hover.Text, hover.Background), textMinimum);
                    Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(pressed.Text, pressed.Background), textMinimum);
                    Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(disabled.Text, disabled.Background), 3.0);
                    if(high) Assert.AreEqual(palette.ButtonBackground, normal.Background, "High contrast keeps the strong base button color.");
                }
                var primary = AccessibilityButtonVisual.Resolve(palette, AccessibilityButtonRole.Primary, true, false, false, false);
                Assert.AreEqual(palette.ButtonBackground, primary.Background);
            }
        }

        private static string Item(string[] items, string prefix)
        {
            return (items ?? Array.Empty<string>()).FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length);
        }

        private static void DeleteFileSuffixes(string path)
        {
            if(string.IsNullOrEmpty(path)) return;
            foreach(string candidate in new[] {path, path + ".tmp", path + ".previous"})
            {
                try { if(File.Exists(candidate)) File.Delete(candidate); } catch { }
            }
        }

        [Test]
        public void ActualStudyWindowUsesOneWindowForSettingsAndRetainsReviewReturn()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            foreach(var window in Resources.FindObjectsOfTypeAll<StudyWindow>()) UnityEngine.Object.DestroyImmediate(window);
            foreach(var window in Resources.FindObjectsOfTypeAll<TutorSettingsWindow>()) UnityEngine.Object.DestroyImmediate(window);
            try
            {
                var study = StudyWindow.ShowView(false);
                Assert.IsNotNull(study);
                Assert.AreEqual("review", Item(StudyWindow.StateItems(), "view="));
                long identity = TutorIdentity.ObjectId(study);

                TutorSettingsWindow.Open();
                var studies = Resources.FindObjectsOfTypeAll<StudyWindow>();
                Assert.AreEqual(1, studies.Length, "Settings must use the single Tutor Study EditorWindow.");
                Assert.AreEqual(identity, TutorIdentity.ObjectId(studies[0]), "Opening Settings must keep the same window instance.");
                Assert.AreEqual(0, Resources.FindObjectsOfTypeAll<TutorSettingsWindow>().Length, "No standalone Settings window may be created.");
                string settingsState = string.Join("\n", StudyWindow.StateItems());
                StringAssert.Contains("window=Tutor Study", settingsState);
                StringAssert.Contains("view=settings", settingsState);
                StringAssert.Contains("returnView=review", settingsState);
                Assert.IsTrue(StudyWindow.RemoteControl("focus").Contains("view=settings"));
                StudyWindow.ShowPreviousView();
                Assert.AreEqual("review", Item(StudyWindow.StateItems(), "view="), "Leaving Settings returns to the previous Review view.");
                Assert.AreEqual(identity, TutorIdentity.ObjectId(study));
                Assert.IsTrue(StudyWindow.RemoteControl("settings").Contains("view=settings"));
                Assert.IsTrue(StudyWindow.RemoteControl("lessons").Contains("view=lessons"));
                Assert.IsTrue(StudyWindow.RemoteControl("review").Contains("view=review"));
                Assert.AreEqual(1, Resources.FindObjectsOfTypeAll<StudyWindow>().Length);
            }
            finally
            {
                foreach(var window in Resources.FindObjectsOfTypeAll<StudyWindow>()) UnityEngine.Object.DestroyImmediate(window);
                foreach(var window in Resources.FindObjectsOfTypeAll<TutorSettingsWindow>()) UnityEngine.Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void ActualSettingsNavigationInvalidatesPendingConfirmationAndLeavesLessonProgressUnchanged()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            string oldDev = Lessons.ActiveDeveloper;
            string dev = "v1371-buttons-" + Guid.NewGuid().ToString("N");
            string profile = null, tempPath = null;
            foreach(var window in Resources.FindObjectsOfTypeAll<StudyWindow>()) UnityEngine.Object.DestroyImmediate(window);
            foreach(var window in Resources.FindObjectsOfTypeAll<TutorSettingsWindow>()) UnityEngine.Object.DestroyImmediate(window);
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                var pack = new Lessons.Pack
                {
                    id = "v1371-buttons-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    title = "Temporary movement lesson",
                    requires = "",
                    steps = new[]
                    {
                        new Lessons.Step {text = "Explain how movement works.", kind = "reviewCheckpoint", hint = "Hidden hint"},
                        new Lessons.Step {text = "Confirm the target exists.", kind = "exists", target = "MainCamera"}
                    }
                };
                Lessons.SetTemporary(pack);
                StudyWindow.ShowView(true);
                Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(pack, 0));
                Assert.IsTrue(Lessons.ConfirmationPending);
                int beforeIndex = Lessons.ProgressFor(pack).index;
                bool beforeHint = Lessons.ProgressFor(pack).hint;

                TutorSettingsWindow.Open();
                Assert.IsFalse(Lessons.ConfirmationPending, "Navigating away from Lesson invalidates the pending review confirmation.");
                string state = string.Join("\n", StudyWindow.StateItems());
                StringAssert.Contains("view=settings", state);
                StringAssert.Contains("returnView=lessons", state);
                StringAssert.Contains("id=" + pack.id, state, "Lesson state stays visible while Settings is selected.");
                StringAssert.Contains("index=0", state);
                StringAssert.Contains("hintRevealed=false", state);
                Assert.AreEqual(beforeIndex, Lessons.ProgressFor(pack).index);
                Assert.IsFalse(Lessons.ProgressFor(pack).hint);
                Assert.AreEqual(beforeHint, Lessons.ProgressFor(pack).hint);

                StudyWindow.ShowPreviousView();
                Assert.AreEqual("lessons", Item(StudyWindow.StateItems(), "view="), "Settings returns to the retained Lesson view.");
                Assert.AreEqual(0, Lessons.ProgressFor(pack).index, "Opening Settings and returning must not advance the lesson.");
                Assert.IsFalse(Lessons.ProgressFor(pack).hint);
                Assert.IsFalse(Lessons.ConfirmationPending);
                Assert.IsTrue(Lessons.TemporaryActive);
            }
            finally
            {
                try { if(Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                foreach(var window in Resources.FindObjectsOfTypeAll<StudyWindow>()) UnityEngine.Object.DestroyImmediate(window);
                foreach(var window in Resources.FindObjectsOfTypeAll<TutorSettingsWindow>()) UnityEngine.Object.DestroyImmediate(window);
            }
        }
    }
}
