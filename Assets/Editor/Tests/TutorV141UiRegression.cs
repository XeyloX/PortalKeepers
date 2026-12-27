using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV141UiRegression
    {
        private static readonly string[] ExpectedToolbarOrder = {"lessons.hint", "lessons.highlight", "lessons.back", "lessons.next"};

        private static List<TutorLayoutRecord> Records() => new List<TutorLayoutRecord>(TutorAccessibilityUI.LastFrame);

        private static void RepaintNow(EditorWindow window)
        {
            var repaint = typeof(EditorWindow).GetMethod("RepaintImmediately", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(repaint, "EditorWindow.RepaintImmediately must be available for actual GUI layout verification.");
            repaint.Invoke(window, null);
        }

        private static void DestroyStudyWindows()
        {
            foreach(var window in Resources.FindObjectsOfTypeAll<StudyWindow>()) UnityEngine.Object.DestroyImmediate(window);
            foreach(var window in Resources.FindObjectsOfTypeAll<TutorSettingsWindow>()) UnityEngine.Object.DestroyImmediate(window);
        }

        private static void DeleteFileSuffixes(string path)
        {
            if(string.IsNullOrEmpty(path)) return;
            foreach(string candidate in new[] {path, path + ".tmp", path + ".previous"})
            {
                try { if(File.Exists(candidate)) File.Delete(candidate); } catch { }
            }
        }

        private static bool Overlaps(Rect a, Rect b)
        {
            return a.y + 0.5f < b.yMax && b.y + 0.5f < a.yMax && a.x + 0.5f < b.xMax && b.x + 0.5f < a.xMax;
        }

        private static string Short(string text) => text == null ? "" : text.Length <= 34 ? text : text.Substring(0, 34);

        [Test]
        public void TaskPanelPaletteIsNeutralSubtleAndThemeAwareAcrossSkinAndHighContrast()
        {
            foreach(bool dark in new[] {false, true})
            foreach(bool highContrast in new[] {false, true})
            {
                var palette = AccessibilityTheme.Resolve(dark, highContrast);
                string context = (dark ? "dark" : "light") + (highContrast ? " high-contrast" : " normal");
                Assert.AreEqual(palette.TaskPanelBackground.R, palette.TaskPanelBackground.G, context + " panel background stays neutral gray");
                Assert.AreEqual(palette.TaskPanelBackground.G, palette.TaskPanelBackground.B, context + " panel background stays neutral gray");
                Assert.AreEqual(palette.TaskPanelBorder.R, palette.TaskPanelBorder.G, context + " panel border stays neutral gray");
                Assert.AreEqual(palette.TaskPanelBorder.G, palette.TaskPanelBorder.B, context + " panel border stays neutral gray");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(palette.Text, palette.TaskPanelBackground), 7.0, context + " primary text remains readable on the panel");
                Assert.GreaterOrEqual(AccessibilityColor.ContrastRatio(palette.MutedText, palette.TaskPanelBackground), 4.5, context + " secondary text remains readable on the panel");
                double borderContrast = AccessibilityColor.ContrastRatio(palette.TaskPanelBorder, palette.TaskPanelBackground);
                if(highContrast)
                {
                    Assert.GreaterOrEqual(borderContrast, 7.0, context + " opt-in high contrast keeps a strong panel boundary");
                    Assert.IsTrue(palette.HighContrast);
                }
                else
                {
                    double pageContrast = AccessibilityColor.ContrastRatio(palette.TaskPanelBackground, palette.Background);
                    Assert.Greater(pageContrast, 1.02, context + " normal panel is subtly distinct from the page, never a hard contrast block");
                    Assert.LessOrEqual(pageContrast, 1.35, context + " normal panel stays understated");
                    Assert.GreaterOrEqual(borderContrast, 1.35, context + " normal border is visible without being colorful or heavy");
                    Assert.LessOrEqual(borderContrast, 3.0, context + " normal border stays subtle");
                    Assert.IsFalse(palette.HighContrast);
                }
            }
        }

        [Test]
        public void TaskHeadingUsesExistingScaleAtModeratelyLargerSize()
        {
            foreach(int scale in AccessibilityScale.Steps)
            {
                int body = AccessibilityLayout.BodyFontSize(scale);
                Assert.AreEqual(Mathf.Max(9, Mathf.RoundToInt(12f * (scale / 100f))), body, "Body size follows the existing text scale");
                int heading = AccessibilityLayout.TaskHeadingFontSize(body);
                double ratio = heading / (double)body;
                Assert.GreaterOrEqual(ratio, 1.15, "Heading is at least 1.15x body at scale " + scale);
                Assert.LessOrEqual(ratio, 1.25, "Heading is at most 1.25x body at scale " + scale);
                Assert.Greater(heading, body);
                Assert.LessOrEqual(heading, 26, "Heading never becomes display-sized");
            }
            CollectionAssert.AreEqual(new[] {100, 125, 150, 175}, AccessibilityScale.Steps, "Supported text scales are preserved");
        }

        private static Lessons.Pack TaskPanelPack(string id, string targetName)
        {
            return new Lessons.Pack
            {
                id = id,
                title = "Player movement task panel lesson",
                requires = "",
                steps = new[]
                {
                    new Lessons.Step
                    {
                        text = "Move the Player with PlayerMovement.Update\nPress W or the arrow keys (המקשים), then check `Input.GetAxis` in PlayerMovement.cs at Assets/Scripts/PlayerMovement.cs.\nWhy: Movement translates input into motion so the controller feels responsive.",
                        kind = "exists",
                        target = targetName,
                        hint = "Press W or the Up arrow while in Play Mode."
                    },
                    new Lessons.Step
                    {
                        text = "Explain how PlayerMovement.Update works\nDescribe the input line and the movement result in your own words.",
                        kind = "reviewCheckpoint"
                    }
                }
            };
        }

        private static void AssertContentInsidePanel(List<TutorLayoutRecord> records, TutorLayoutRecord panel, float windowWidth, float scale, bool rtl, string context)
        {
            float padding = AccessibilityLayout.TaskPanelPadding;
            int toolbarEnd = -1;
            for(int i = 0; i < records.Count; i++)
                if(records[i].Kind == "button" && ExpectedToolbarOrder.Contains(records[i].Id)) toolbarEnd = i;
            // Scroll-view content resets to local coordinates, so filter out
            // the fixed header/toolbar records before checking panel padding.
            var inner = records.Skip(toolbarEnd + 1).Where(r => r != panel && r.Kind != "panel" && r.Rect.y + 0.5f >= panel.Rect.y && r.Rect.yMax <= panel.Rect.yMax + 0.5f).ToList();
            Assert.Greater(inner.Count, 2, context + " task content is rendered inside the panel");
            Assert.Greater(panel.Rect.width, 160f, context + " panel keeps a usable content column");
            Assert.LessOrEqual(panel.Rect.width, windowWidth - 24f + 1f, context + " panel stays inside the window content column");
            float contentTop = panel.Rect.y + AccessibilityLayout.TaskPanelVerticalPadding;
            float firstTop = inner.Min(r => r.Rect.y);
            float lastBottom = inner.Max(r => r.Rect.yMax);
            Assert.GreaterOrEqual(firstTop, contentTop - 1f, context + " panel applies top padding");
            Assert.LessOrEqual(lastBottom, panel.Rect.yMax - AccessibilityLayout.TaskPanelVerticalPadding + 1.5f, context + " panel applies bottom padding");
            Assert.GreaterOrEqual(panel.Rect.yMax, inner.Max(r => r.Rect.yMax) - 0.5f, context + " panel contains its content in layout flow");

            foreach(var record in inner)
            {
                Assert.GreaterOrEqual(record.Rect.x + 0.5f, panel.Rect.x + padding - 0.5f, context + " " + record.Kind + " respects horizontal panel padding: " + Short(record.Label));
                Assert.LessOrEqual(record.Rect.xMax, panel.Rect.xMax - padding + 0.5f, context + " " + record.Kind + " fits inside padded panel width: " + Short(record.Label));
                if(record.Kind != "label" && record.Kind != "status") continue;
                var source = record.Bold ? EditorStyles.boldLabel : (record.Mini ? EditorStyles.miniLabel : EditorStyles.label);
                var style = new GUIStyle(source)
                {
                    fontSize = Mathf.Max(9, Mathf.RoundToInt(record.FontSize)),
                    wordWrap = true,
                    richText = false,
                    margin = new RectOffset(0, 0, 0, 0),
                    padding = new RectOffset(0, 0, 0, 0)
                };
                float required = Mathf.Ceil(style.CalcHeight(new GUIContent(record.Text), Mathf.Max(1f, record.Rect.width)));
                Assert.GreaterOrEqual(record.Rect.height + 0.5f, required, context + " no clipped or truncated task text at scale " + scale + " rtl=" + rtl + " fontSize=" + record.FontSize + ": " + Short(record.Label));
                Assert.GreaterOrEqual(record.Rect.height, record.FontSize, context + " text rows stay at least one line tall");
            }
            for(int i = 0; i < inner.Count; i++)
            for(int j = i + 1; j < inner.Count; j++)
            {
                if(Overlaps(inner[i].Rect, inner[j].Rect))
                    Assert.Fail(context + " task panel content overlaps: " + inner[i].Kind + " '" + Short(inner[i].Label) + "' vs " + inner[j].Kind + " '" + Short(inner[j].Label) + "'");
            }
        }

        [Test]
        public void ActualTaskPanelKeepsTaskFocusedStableAndBoundedAcrossStatesWidthsScalesAndDirection()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphical Editor to paint actual EditorWindow layout.");
            string oldDev = Lessons.ActiveDeveloper;
            int oldScale = TutorLearningPanel.TextScalePercent;
            int oldDirection = TutorLearningPanel.RightToLeftOverride;
            bool oldAutoAdvance = TutorHub.AutoAdvance;
            string dev = "v141-ui-panel-" + Guid.NewGuid().ToString("N");
            string profile = null, tempPath = null;
            var targets = new List<GameObject>();
            DestroyStudyWindows();
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                TutorHub.AutoAdvance = false;
                var configs = new[]
                {
                    (width: 882f, scale: 100, mode: TutorLearningPanel.DirectionLeftToRight),
                    (width: 420f, scale: 100, mode: TutorLearningPanel.DirectionRightToLeft),
                    (width: 360f, scale: 100, mode: TutorLearningPanel.DirectionAuto),
                    (width: 360f, scale: 175, mode: TutorLearningPanel.DirectionLeftToRight),
                    (width: 360f, scale: 175, mode: TutorLearningPanel.DirectionRightToLeft)
                };
                foreach(var config in configs)
                {
                    string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
                    string targetName = "V141TaskTarget_" + suffix;
                    var target = new GameObject(targetName);
                    targets.Add(target);
                    string packId = "v141-task-panel-" + suffix;
                    var pack = TaskPanelPack(packId, targetName);
                    TutorLearningPanel.TextScalePercent = config.scale;
                    TutorLearningPanel.RightToLeftOverride = config.mode;
                    Lessons.SetTemporary(pack);
                    var activePack = Lessons.FindPack(packId);
                    var progress = Lessons.ProgressFor(activePack);
                    progress.index = 0;
                    progress.hint = false;
                    Lessons.SaveProgress();
                    bool rtl = TutorLearningPanel.RightToLeft;
                    Assert.AreEqual(config.mode != TutorLearningPanel.DirectionLeftToRight, rtl, "Automatic direction follows the Hebrew task text; manual overrides stay explicit.");
                    string context = $"width={config.width} scale={config.scale} mode={config.mode} rtl={rtl}";

                    var study = StudyWindow.ShowView(true);
                    study.position = new Rect(80f, 80f, config.width, 760f);
                    RepaintNow(study);
                    var first = Records();
                    var firstPanel = first.SingleOrDefault(r => r.Kind == "panel" && r.Id == "lesson.task");
                    Assert.IsNotNull(firstPanel, context + " active task must be wrapped in one task panel");
                    Assert.AreEqual(1, first.Count(r => r.Kind == "panel"), context + " only one task panel is drawn for the active step");

                    var title = "Move the Player with PlayerMovement.Update";
                    var howTo = "Press W or the arrow keys (המקשים), then check `Input.GetAxis` in PlayerMovement.cs at Assets/Scripts/PlayerMovement.cs.";
                    var why = "Movement translates input into motion so the controller feels responsive.";
                    var heading = first.SingleOrDefault(r => r.Kind == "label" && r.Label == title);
                    var body = first.SingleOrDefault(r => r.Kind == "label" && r.Label == howTo);
                    var whyRecord = first.SingleOrDefault(r => r.Kind == "label" && r.Label == why);
                    var done = first.SingleOrDefault(r => r.Kind == "status" && r.Label.Contains("DONE"));
                    Assert.IsNotNull(heading, context + " task heading renders its exact title");
                    Assert.IsNotNull(body, context + " task how-to renders as body text");
                    Assert.IsNotNull(whyRecord, context + " task why renders as subordinate context");
                    Assert.IsNotNull(done, context + " verification status stays inside the task panel");
                    Assert.IsTrue(heading.Bold, "Task heading uses the bold face");
                    Assert.GreaterOrEqual(heading.FontSize, Math.Round(body.FontSize * 1.15f), context + " heading is moderately larger than body text");
                    Assert.LessOrEqual(heading.FontSize, Math.Round(body.FontSize * 1.25f) + 0.01f, context + " heading stays close to body size");
                    Assert.IsTrue(whyRecord.Mini && whyRecord.Muted, "Why context is subordinate");
                    Assert.LessOrEqual(whyRecord.FontSize, body.FontSize, "Why context never outranks body text");
                    Assert.LessOrEqual(done.FontSize, heading.FontSize, "Status never outranks the task heading");
                    Assert.IsTrue(first.IndexOf(heading) < first.IndexOf(body) && first.IndexOf(body) < first.IndexOf(done), context + " heading, instructions and status keep reading order");
                    Assert.IsFalse(first.Any(r => r.Kind == "label" && r.Label.StartsWith("Hint:")), "Hidden hint is not auto-revealed");
                    Assert.IsFalse(first.Any(r => r.Kind == "button" && r.Id == "lessons.confirm-review"), "Review confirmation is not offered on a normal step");
                    AssertContentInsidePanel(first, firstPanel, config.width, config.scale, rtl, context);

                    var toolbar = first.Where(r => r.Kind == "button" && ExpectedToolbarOrder.Contains(r.Id)).ToDictionary(r => r.Id);
                    CollectionAssert.AreEqual(ExpectedToolbarOrder, toolbar.Values.OrderBy(r => Math.Round(r.Rect.y, 2)).ThenBy(r => r.Rect.x).Select(r => r.Id).ToArray(), "Toolbar stays Hint, Highlight, Back, Next");
                    int panelRecordIndex = first.IndexOf(firstPanel);
                    foreach(var button in toolbar.Values)
                    {
                        // The toolbar is drawn outside the scroll view before its
                        // content; scroll-content records use scroll-local Y, so
                        // prove order structurally and x bounds numerically.
                        Assert.Less(first.IndexOf(button), panelRecordIndex, context + " toolbar stays before the task panel in the draw order");
                        Assert.LessOrEqual(button.Rect.xMax, config.width - 10f, context + " toolbar stays inside window width");
                    }
                    var allowedButtons = new HashSet<string>(ExpectedToolbarOrder) {"lessons.details-toggle", "lessons.close-menu", "study.tab.lessons", "study.tab.review", "study.tab.settings"};
                    foreach(var button in first.Where(r => r.Kind == "button"))
                        Assert.IsTrue(allowedButtons.Contains(button.Id), context + " no extra control is added to the task view: " + button.Id);
                    var detailsToggle = first.SingleOrDefault(r => r.Kind == "button" && r.Id == "lessons.details-toggle");
                    Assert.IsNotNull(detailsToggle, "Secondary Lesson details control remains available");
                    Assert.GreaterOrEqual(detailsToggle.Rect.y, firstPanel.Rect.yMax - 0.5f, "Secondary details sit below the task panel");
                    Assert.IsFalse(first.Any(r => r.Kind == "label" && (r.Label == "Task" || r.Label == "Current task" || r.Label == "Objective" || r.Label == "Activity")), "No filler label is added to the task panel");

                    // Revealed hint stays inside the panel and does not move the toolbar.
                    progress = Lessons.ProgressFor(activePack);
                    progress.hint = true;
                    Lessons.SaveProgress();
                    RepaintNow(study);
                    var hinted = Records();
                    var hintedPanel = hinted.Single(r => r.Kind == "panel" && r.Id == "lesson.task");
                    var hint = hinted.SingleOrDefault(r => r.Kind == "label" && r.Label.StartsWith("Hint:"));
                    Assert.IsNotNull(hint, context + " revealed hint appears in the body");
                    Assert.GreaterOrEqual(hint.Rect.y, body.Rect.yMax - 0.5f, context + " hint appears below instructions");
                    AssertContentInsidePanel(hinted, hintedPanel, config.width, config.scale, rtl, context + " hint");
                    foreach(var id in ExpectedToolbarOrder)
                    {
                        var before = toolbar[id].Rect;
                        var after = hinted.Single(r => r.Kind == "button" && r.Id == id).Rect;
                        Assert.AreEqual(before.x, after.x, 0.01f, context + " toolbar x stable after hint " + id);
                        Assert.AreEqual(before.y, after.y, 0.01f, context + " toolbar y stable after hint " + id);
                        Assert.AreEqual(before.width, after.width, 0.01f, context + " toolbar width stable after hint " + id);
                        Assert.AreEqual(before.height, after.height, 0.01f, context + " toolbar height stable after hint " + id);
                    }

                    // Review step: review instruction becomes the heading; confirmation actions stay in-panel.
                    progress = Lessons.ProgressFor(activePack);
                    progress.index = 1;
                    progress.hint = false;
                    Lessons.SaveProgress();
                    RepaintNow(study);
                    var review = Records();
                    var reviewPanel = review.Single(r => r.Kind == "panel" && r.Id == "lesson.task");
                    var reviewHeading = review.SingleOrDefault(r => r.Kind == "label" && r.Label == TutorLearningPanel.ReviewInstruction(activePack, activePack.steps[1]));
                    Assert.IsNotNull(reviewHeading, context + " review step uses the task heading");
                    Assert.IsTrue(reviewHeading.Bold);
                    Assert.GreaterOrEqual(reviewHeading.FontSize, Math.Round(body.FontSize * 1.15f));
                    Assert.LessOrEqual(reviewHeading.FontSize, Math.Round(body.FontSize * 1.25f) + 0.01f);
                    Assert.IsTrue(review.Any(r => r.Kind == "label" && r.Label == "Final step. Confirming Next finishes the lesson."), "Final-step context remains");
                    AssertContentInsidePanel(review, reviewPanel, config.width, config.scale, rtl, context + " review");
                    foreach(var id in ExpectedToolbarOrder)
                    {
                        var before = toolbar[id].Rect;
                        var after = review.Single(r => r.Kind == "button" && r.Id == id).Rect;
                        Assert.AreEqual(before.x, after.x, 0.01f, context + " toolbar x stable on review " + id);
                        Assert.AreEqual(before.y, after.y, 0.01f, context + " toolbar y stable on review " + id);
                        Assert.AreEqual(before.width, after.width, 0.01f, context + " toolbar width stable on review " + id);
                        Assert.AreEqual(before.height, after.height, 0.01f, context + " toolbar height stable on review " + id);
                    }
                    Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(activePack, 1));
                    RepaintNow(study);
                    var pending = Records();
                    var pendingPanel = pending.Single(r => r.Kind == "panel" && r.Id == "lesson.task");
                    var confirm = pending.SingleOrDefault(r => r.Kind == "button" && r.Id == "lessons.confirm-review");
                    var cancel = pending.SingleOrDefault(r => r.Kind == "button" && r.Id == "lessons.cancel-review");
                    Assert.IsNotNull(confirm, "Pending review offers explicit confirmation inside the panel");
                    Assert.IsNotNull(cancel, "Pending review offers cancel inside the panel");
                    AssertContentInsidePanel(pending, pendingPanel, config.width, config.scale, rtl, context + " review-pending");
                    foreach(var id in ExpectedToolbarOrder)
                    {
                        var before = toolbar[id].Rect;
                        var after = pending.Single(r => r.Kind == "button" && r.Id == id).Rect;
                        Assert.AreEqual(before.x, after.x, 0.01f, context + " toolbar x stable while pending " + id);
                        Assert.AreEqual(before.y, after.y, 0.01f, context + " toolbar y stable while pending " + id);
                    }
                    Assert.IsTrue(Lessons.CancelPendingConfirmation());
                    Assert.IsFalse(Lessons.ProgressFor(activePack).hint, "Review flow never auto-reveals hints");

                    DestroyStudyWindows();
                }
            }
            finally
            {
                try { if(Lessons.ConfirmationPending || Lessons.CloseConfirmationPending) Lessons.CancelPendingUi(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                foreach(var go in targets) if(go != null) UnityEngine.Object.DestroyImmediate(go);
                try { typeof(Lessons).GetField("scroll", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.SetValue(null, Vector2.zero); } catch { }
                TutorLearningPanel.TextScalePercent = oldScale;
                TutorLearningPanel.RightToLeftOverride = oldDirection;
                TutorHub.AutoAdvance = oldAutoAdvance;
                DestroyStudyWindows();
            }
        }

        [Test]
        public void InactiveLessonFlowAfterReloadIsReportedSeparatelyFromTheActiveLessonView()
        {
            string oldDev = Lessons.ActiveDeveloper;
            bool oldAutoAdvance = TutorHub.AutoAdvance;
            bool oldAutoHighlight = TutorHub.AutoHighlight;
            string dev = "v141-ui-reload-" + Guid.NewGuid().ToString("N");
            string profile = null, tempPath = null;
            var targets = new List<GameObject>();
            DestroyStudyWindows();
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
                string targetName = "V141ReloadTarget_" + suffix;
                var target = new GameObject(targetName);
                targets.Add(target);
                string packId = "v141-reload-flow-" + suffix;
                Lessons.SetTemporary(TaskPanelPack(packId, targetName));
                var activePack = Lessons.FindPack(packId);
                var progress = Lessons.ProgressFor(activePack);
                progress.index = 0;
                progress.hint = false;
                Lessons.SaveProgress();
                TutorHub.AutoAdvance = true;
                TutorHub.AutoHighlight = true;
                TutorLessonFlow.TestReset();

                var study = StudyWindow.ShowView(true);
                Assert.IsTrue(TutorLessonFlow.ViewActive, "Opening the Lesson view arms verified-step pacing immediately.");
                string openState = string.Join("\n", StudyWindow.StateItems());
                StringAssert.Contains("progressViewActive=true", openState);
                StringAssert.Contains("progressMode=auto", openState);

                // Simulate the post-reload lifecycle: static flow state is gone
                // (view inactive), then a catalog/progress reload marks context
                // changed. Current().state alone becomes "idle" even though the
                // window is not driving anything. The explicit view-active flag
                // must distinguish that from a live stalled view.
                DestroyStudyWindows();
                TutorLessonFlow.TestReset();
                Assert.AreEqual("inactive", TutorLessonFlow.Current().state);
                Assert.IsFalse(TutorLessonFlow.ViewActive);
                Lessons.Reload();
                Assert.AreEqual("inactive", TutorLessonFlow.Current().state, "Context reload reports inactive when no lesson view is driving pacing, even with automatic mode enabled.");
                Assert.IsTrue(TutorLessonFlow.Current().automaticEnabled, "Automatic mode preference survives the reload simulation.");
                Assert.IsFalse(TutorLessonFlow.ViewActive, "The idle state is not driven by an active lesson view.");
                string inactiveState = string.Join("\n", StudyWindow.StateItems());
                StringAssert.Contains("progressState=inactive", inactiveState);
                StringAssert.Contains("progressViewActive=false", inactiveState);

                // Reopening the Lesson view reactivates pacing, and OnFocus also
                // re-arms an already open Lesson view after transient focus loss.
                study = StudyWindow.ShowView(true);
                Assert.IsTrue(TutorLessonFlow.ViewActive);
                TutorLessonFlow.NotifyUiInactive();
                Assert.IsFalse(TutorLessonFlow.ViewActive);
                var onFocus = typeof(StudyWindow).GetMethod("OnFocus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(onFocus, "StudyWindow raises the lesson pacing heartbeat when focused.");
                onFocus.Invoke(study, null);
                Assert.IsTrue(TutorLessonFlow.ViewActive, "Focusing the open Lesson view re-arms pacing without changing progress or preferences.");
                StringAssert.Contains("progressViewActive=true", string.Join("\n", StudyWindow.StateItems()));
                StudyWindow.ShowView(false);
                Assert.IsFalse(TutorLessonFlow.ViewActive, "Review view never drives lesson pacing.");
                onFocus.Invoke(study, null);
                Assert.IsFalse(TutorLessonFlow.ViewActive, "Focusing the Review view never arms lesson pacing.");
                StringAssert.Contains("progressViewActive=false", string.Join("\n", StudyWindow.StateItems()));
            }
            finally
            {
                TutorLessonFlow.TestReset();
                try { Lessons.ClearTemporary(); } catch { }
                TutorHub.AutoAdvance = oldAutoAdvance;
                TutorHub.AutoHighlight = oldAutoHighlight;
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                foreach(var go in targets) if(go != null) UnityEngine.Object.DestroyImmediate(go);
                DestroyStudyWindows();
            }
        }
    }
}
