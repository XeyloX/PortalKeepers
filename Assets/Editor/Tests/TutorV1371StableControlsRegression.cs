using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class V1371LayoutProbeWindow : EditorWindow
    {
        public Action<TutorAccessibilitySession, Action<string, Rect>> DrawContent;
        public readonly List<(string kind, string text, Rect rect)> Results = new List<(string, string, Rect)>();
        private List<(string kind, string text, Rect rect)> passResults;
        public int Repaints;
        public float LastWidth;
        public EventType LastEventType;

        public void OnGUI()
        {
            LastWidth = position.width;
            LastEventType = Event.current != null ? Event.current.type : EventType.Ignore;
            if(Event.current != null && Event.current.type == EventType.Repaint)
            {
                passResults = new List<(string, string, Rect)>();
                Results.Clear();
            }
            var session = new TutorAccessibilitySession();
            TutorAccessibilityUI.Begin(session, position.width);
            try
            {
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                try
                {
                    GUILayout.Space(12f);
                    GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                    try
                    {
                        DrawContent?.Invoke(session, (kind, rect) =>
                        {
                            if(Event.current != null && Event.current.type == EventType.Repaint)
                                passResults?.Add((kind, "", rect));
                        });
                    }
                    finally
                    {
                        GUILayout.EndVertical();
                    }
                    GUILayout.Space(12f);
                }
                finally
                {
                    GUILayout.EndHorizontal();
                }
                if(Event.current != null && Event.current.type == EventType.Repaint)
                {
                    Repaints++;
                    if(passResults != null) Results.AddRange(passResults);
                }
            }
            finally
            {
                TutorAccessibilityUI.End(session);
            }
        }
    }

    public sealed class TutorV1371StableControlsRegression
    {
        private const string LongWelcome = "No lesson is active yet. Your AI tutor can create a short, hands-on lesson for this project. Tutor Study works with the AI client you already use; it does not chat by itself and never changes your project without your approval.";
        private const string LongPath = "Assets/VeryLongFolderNameWithoutSpaces/AnotherExtremelyLongFolderSegment/ThirdExtremelyLongSegment/ThisIsAnExtremelyLongIdentifierWithoutAnyWhitespace_1234567890_abcdefghijklmnopqrstuvwxyz.cs";

        private static void DeleteProbe(V1371LayoutProbeWindow window)
        {
            if(window != null) UnityEngine.Object.DestroyImmediate(window);
        }

        private static V1371LayoutProbeWindow CreateProbe(float width, Action<TutorAccessibilitySession, Action<string, Rect>> draw)
        {
            var window = ScriptableObject.CreateInstance<V1371LayoutProbeWindow>();
            window.titleContent = new GUIContent("v1371 layout probe");
            window.DrawContent = draw;
            var rect = new Rect(80f, 80f, width, 700f);
            window.position = rect;
            window.Show();
            window.position = rect;
            return window;
        }

        private static void RepaintProbe(V1371LayoutProbeWindow window)
        {
            var repaint = typeof(EditorWindow).GetMethod("RepaintImmediately", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(repaint, "EditorWindow.RepaintImmediately must be available for actual GUI layout verification.");
            repaint.Invoke(window, null);
        }

        private static float ExpectedHeight(string text, float width, bool bold, bool mini, bool status, bool banner, int scale, bool rtl, out float fontSize)
        {
            var source = bold ? EditorStyles.boldLabel : (mini ? EditorStyles.miniLabel : EditorStyles.label);
            int baseSize = source.fontSize > 0 ? source.fontSize : 12;
            fontSize = Mathf.Max(9f, Mathf.RoundToInt(baseSize * (scale / 100f)));
            var style = new GUIStyle(source)
            {
                fontSize = Mathf.RoundToInt(fontSize),
                wordWrap = true,
                richText = false
            };
            if(status || banner)
            {
                style.padding = banner ? new RectOffset(8, 8, 6, 6) : new RectOffset(0, 0, 0, 0);
                style.margin = new RectOffset(0, 0, 0, 0);
            }
            var plan = AccessibilityText.Plan(text, rtl);
            style.alignment = plan.Alignment == AccessibilityTextAlign.Right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            return style.CalcHeight(new GUIContent(plan.Text), Mathf.Max(1f, width));
        }

        [Test]
        public void ActualGuiWrappedLabelStatusAndBannerAllocateAtLeastCalcHeightAtWideAndNarrowWidths()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphical Editor to paint actual EditorWindow layout.");
            int oldScale = TutorLearningPanel.TextScalePercent;
            int oldDirection = TutorLearningPanel.RightToLeftOverride;
            var failures = new List<string>();
            try
            {
                var scales = new List<int>(AccessibilityScale.Steps);
                Assert.Contains(175, scales, "Supported text scale limits must include the maximum visual scale.");
                foreach(float width in new[] {882f, 420f, 300f})
                foreach(int requestedScale in scales)
                foreach(bool rtl in new[] {false, true})
                {
                    TutorLearningPanel.TextScalePercent = requestedScale;
                    int scale = TutorLearningPanel.TextScalePercent;
                    Assert.AreEqual(requestedScale, scale, "Test uses supported scale steps.");
                    TutorLearningPanel.RightToLeftOverride = rtl ? TutorLearningPanel.DirectionRightToLeft : TutorLearningPanel.DirectionLeftToRight;
                    var measured = new List<(string kind, string text, Rect rect)>();
                    var window = CreateProbe(width, (session, _) =>
                    {
                        bool repaint = Event.current != null && Event.current.type == EventType.Repaint;
                        if(repaint) measured.Clear();
                        void Add(string kind, string text, Rect rect)
                        {
                            if(repaint) measured.Add((kind, text, rect));
                        }
                        var scroll = Vector2.zero;
                        scroll = EditorGUILayout.BeginScrollView(scroll);
                        try
                        {
                            GUILayout.Space(4f);
                            TutorAccessibilityUI.Label(session, LongWelcome);
                            Add("label", LongWelcome, GUILayoutUtility.GetLastRect());
                            GUILayout.Space(2f);
                            TutorAccessibilityUI.Label(session, LongPath, muted: true);
                            Add("path", LongPath, GUILayoutUtility.GetLastRect());
                            GUILayout.Space(2f);
                            var statusText = "Warning: " + LongWelcome + " " + LongPath;
                            TutorAccessibilityUI.Status(session, AccessibleStatus.Create(AccessibilityTone.Warning, statusText));
                            Add("status", statusText, GUILayoutUtility.GetLastRect());
                            GUILayout.Space(2f);
                            var bannerText = "Error: " + LongWelcome + " " + LongPath;
                            TutorAccessibilityUI.Banner(session, AccessibleStatus.Create(AccessibilityTone.Error, bannerText));
                            Add("banner", AccessibilityStatusPresentation.Text(AccessibleStatus.Create(AccessibilityTone.Error, bannerText)), GUILayoutUtility.GetLastRect());
                            GUILayout.Space(2f);
                            var selectableText = "Preview: " + LongWelcome + " " + LongPath;
                            TutorAccessibilityUI.SelectableText(session, selectableText, 96f);
                            Add("selectable", selectableText, GUILayoutUtility.GetLastRect());
                        }
                        finally
                        {
                            EditorGUILayout.EndScrollView();
                        }
                    });
                    try
                    {
                        RepaintProbe(window);
                        Assert.Greater(window.Repaints, 0, "Actual probe EditorWindow must repaint.");
                        Assert.AreEqual(width, window.LastWidth, 1f, "Probe window must render at the requested width.");
                        Assert.AreEqual(5, measured.Count, "Repaint must capture all five measured elements.");
                        foreach(var item in measured)
                        {
                            float fontSize;
                            float required = item.kind == "selectable"
                                ? ExpectedSelectableHeight(item.text, item.rect.width, scale, rtl, out fontSize)
                                : ExpectedHeight(item.text, item.rect.width,
                                    bold: false, mini: item.kind == "path", status: item.kind == "status" || item.kind == "label" || item.kind == "path",
                                    banner: item.kind == "banner", scale, rtl, out fontSize);
                            if(item.rect.height + 0.5f < required)
                                failures.Add($"width={width} scale={scale} rtl={rtl} {item.kind}: height={item.rect.height:F2} required={required:F2} rectWidth={item.rect.width:F2} text={item.text.Substring(0, Math.Min(32, item.text.Length))}");
                        }
                        for(int i = 0; i + 1 < measured.Count; i++)
                        {
                            if(measured[i + 1].rect.y + 0.5f < measured[i].rect.yMax)
                                failures.Add($"width={width} scale={scale} rtl={rtl} overlap after {measured[i].kind}: bottom={measured[i].rect.yMax:F2} nextTop={measured[i + 1].rect.y:F2}");
                        }
                    }
                    finally
                    {
                        DeleteProbe(window);
                    }
                }
            }
            finally
            {
                TutorLearningPanel.TextScalePercent = oldScale;
                TutorLearningPanel.RightToLeftOverride = oldDirection;
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        private static void RepaintNow(EditorWindow window)
        {
            var repaint = typeof(EditorWindow).GetMethod("RepaintImmediately", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(repaint, "EditorWindow.RepaintImmediately must be available");
            repaint.Invoke(window, null);
        }

        private static List<TutorLayoutRecord> Records() => new List<TutorLayoutRecord>(TutorAccessibilityUI.LastFrame);

        private static TutorLayoutRecord ButtonRecord(List<TutorLayoutRecord> records, string id)
        {
            var record = records.FirstOrDefault(r => r.Kind == "button" && r.Id == id);
            Assert.IsNotNull(record, "Missing expected button " + id + "; got " + string.Join(",", records.Where(r => r.Kind == "button").Select(r => r.Id)));
            return record;
        }

        private static Dictionary<string, TutorLayoutRecord> ToolbarRecords(List<TutorLayoutRecord> records)
        {
            return new Dictionary<string, TutorLayoutRecord>
            {
                ["lessons.hint"] = ButtonRecord(records, "lessons.hint"),
                ["lessons.highlight"] = ButtonRecord(records, "lessons.highlight"),
                ["lessons.back"] = ButtonRecord(records, "lessons.back"),
                ["lessons.next"] = ButtonRecord(records, "lessons.next")
            };
        }

        private static void AssertRectEquals(Rect expected, Rect actual, string context)
        {
            Assert.AreEqual(expected.x, actual.x, 0.01f, context + " x");
            Assert.AreEqual(expected.y, actual.y, 0.01f, context + " y");
            Assert.AreEqual(expected.width, actual.width, 0.01f, context + " width");
            Assert.AreEqual(expected.height, actual.height, 0.01f, context + " height");
        }

        private static void AssertToolbarStable(Dictionary<string, TutorLayoutRecord> baseline, List<TutorLayoutRecord> records, string context)
        {
            var current = ToolbarRecords(records);
            foreach(var id in new[] {"lessons.hint", "lessons.highlight", "lessons.back", "lessons.next"})
            {
                AssertRectEquals(baseline[id].Rect, current[id].Rect, context + " " + id);
                Assert.AreEqual("Hint", current["lessons.hint"].Label);
                Assert.AreEqual("Highlight", current["lessons.highlight"].Label);
                Assert.AreEqual("Back", current["lessons.back"].Label);
                Assert.AreEqual("Next", current["lessons.next"].Label);
            }
        }

        private static void AssertToolbarOrder(Dictionary<string, TutorLayoutRecord> toolbar)
        {
            var ordered = toolbar.Values.OrderBy(r => Math.Round(r.Rect.y, 2)).ThenBy(r => r.Rect.x).Select(r => r.Id).ToArray();
            CollectionAssert.AreEqual(new[] {"lessons.hint", "lessons.highlight", "lessons.back", "lessons.next"}, ordered, "Toolbar order must stay Hint, Highlight, Back, Next");
        }

        private static void DeleteFileSuffixes(string path)
        {
            if(string.IsNullOrEmpty(path)) return;
            foreach(string candidate in new[] {path, path + ".tmp", path + ".previous"})
            {
                try { if(File.Exists(candidate)) File.Delete(candidate); } catch { }
            }
        }

        private static void DestroyStudyWindows()
        {
            foreach(var window in Resources.FindObjectsOfTypeAll<StudyWindow>()) UnityEngine.Object.DestroyImmediate(window);
            foreach(var window in Resources.FindObjectsOfTypeAll<TutorSettingsWindow>()) UnityEngine.Object.DestroyImmediate(window);
        }

        private static Lessons.Pack StablePack(string id, string targetName, string missingName, string assetPath)
        {
            return new Lessons.Pack
            {
                id = id,
                title = "Stable controls regression lesson",
                requires = "",
                steps = new[]
                {
                    new Lessons.Step {text = "Confirm the stable target exists.", kind = "exists", target = targetName, hint = "Use the Hierarchy to inspect the stable target."},
                    new Lessons.Step {text = "Check the target local position property.", kind = "property", target = targetName, component = "Transform", property = "m_LocalPosition", value = "0"},
                    new Lessons.Step {text = "Confirm the stable regression asset exists.", kind = "asset", target = assetPath},
                    new Lessons.Step {text = "Explain how the toolbar preserves stable positions.", kind = "reviewCheckpoint"},
                    new Lessons.Step {text = "Confirm the final stable target exists.", kind = "exists", target = missingName}
                }
            };
        }

        [Test]
        public void ActualScrollViewContentWidthReservesGutterAndRestoresOuterWidth()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphical Editor to paint actual EditorWindow layout.");
            Rect inner = new Rect(), outer = new Rect();
            var window = CreateProbe(435f, (session, _) =>
            {
                bool repaint = Event.current != null && Event.current.type == EventType.Repaint;
                var scroll = Vector2.zero;
                scroll = TutorAccessibilityUI.BeginScrollView(scroll);
                try
                {
                    TutorAccessibilityUI.Label(session, "Inside a scrolling body with wrapped text.");
                    if(repaint) inner = GUILayoutUtility.GetLastRect();
                }
                finally
                {
                    TutorAccessibilityUI.EndScrollView();
                }
                TutorAccessibilityUI.Label(session, "Outside the scrolling body.");
                if(repaint) outer = GUILayoutUtility.GetLastRect();
            });
            try
            {
                RepaintNow(window);
                Assert.Greater(window.Repaints, 0);
                Assert.AreEqual(435f - 24f - 16f, inner.width, 1f, "Scrolled content must reserve the scrollbar gutter and must not allocate a full-width probe inside the scroll content.");
                Assert.AreEqual(435f - 24f, outer.width, 1f, "Leaving the scroll view must restore the outer available width.");
                Assert.Greater(outer.width, inner.width, "Scrolled content stays narrower than the outer column.");
            }
            finally { DeleteProbe(window); }
        }

        [Test]
        public void PureLessonToolbarLayoutDependsOnlyOnWidthAndScale()
        {
            var wide = AccessibilityLayout.ComputeLessonToolbar(858f, 100, 6f);
            Assert.AreEqual(1, wide.Count);
            Assert.AreEqual("0,1,2,3", string.Join(",", wide[0].Indices));
            Assert.AreEqual(858f, wide[0].Width, 0.01f);
            for(int i = 1; i < 4; i++) Assert.AreEqual(wide[0].Widths[0], wide[0].Widths[i], 0.01f);

            var narrow = AccessibilityLayout.ComputeLessonToolbar(360f, 100, 6f);
            Assert.AreEqual(2, narrow.Count, "Narrow width uses a predictable 2x2 arrangement.");
            Assert.AreEqual("0,1", string.Join(",", narrow[0].Indices));
            Assert.AreEqual("2,3", string.Join(",", narrow[1].Indices));
            Assert.AreEqual(narrow[0].Width, narrow[1].Width, 0.01f);
            Assert.AreEqual(narrow[0].Widths[0], narrow[1].Widths[0], 0.01f);

            var scaled = AccessibilityLayout.ComputeLessonToolbar(360f, 175, 6f);
            Assert.AreEqual(2, scaled.Count, "Larger supported text scale uses the same width/scale rule.");
            Assert.AreEqual(narrow[0].Widths[0], scaled[0].Widths[0], 0.01f, "Column widths depend on available width, not state.");
        }

        [Test]
        public void LessonControlStateDisablesUnsafeActionsWithoutRemovingSlots()
        {
            var state = new LessonControlState
            {
                Valid = true, Index = 1, HintAvailable = true, HighlightAvailable = true, BackAvailable = true,
                NextAvailable = true, Passed = true
            };
            Assert.IsTrue(state.HintEnabled);
            Assert.IsTrue(state.HighlightEnabled);
            Assert.IsTrue(state.BackEnabled);
            Assert.IsTrue(state.NextEnabled);

            state.Index = 0;
            Assert.IsFalse(state.BackEnabled, "First step disables Back.");
            state.HintRevealed = true;
            Assert.IsFalse(state.HintEnabled, "Revealed hint disables Hint.");
            state.HintAvailable = false;
            state.HintRevealed = false;
            Assert.IsFalse(state.HintEnabled, "Missing hint disables Hint.");
            state.HighlightAvailable = false;
            Assert.IsFalse(state.HighlightEnabled, "Missing unique target disables Highlight.");
            state.Passed = false;
            Assert.IsFalse(state.NextEnabled, "Failed validation disables Next.");

            var review = new LessonControlState {Valid = true, Index = 1, ReviewCheckpoint = true, BackAvailable = true};
            Assert.IsTrue(review.NextEnabled, "Review checkpoint Next opens confirmation rather than auto-completing.");
            Assert.AreEqual(false, review.Passed);
            foreach(string lockName in new[] {"Busy", "Compiling", "PlayMode", "ConfirmationPending", "CloseConfirmationPending"})
            {
                var locked = new LessonControlState
                {
                    Valid = true, Index = 1, ReviewCheckpoint = true, HintAvailable = true, HighlightAvailable = true,
                    BackAvailable = true, Passed = true, NextAvailable = true
                };
                switch(lockName)
                {
                    case "Busy": locked.Busy = true; break;
                    case "Compiling": locked.Compiling = true; break;
                    case "PlayMode": locked.PlayMode = true; break;
                    case "ConfirmationPending": locked.ConfirmationPending = true; break;
                    case "CloseConfirmationPending": locked.CloseConfirmationPending = true; break;
                }
                Assert.IsFalse(locked.HintEnabled, lockName + " disables Hint");
                Assert.IsFalse(locked.HighlightEnabled, lockName + " disables Highlight");
                Assert.IsFalse(locked.BackEnabled, lockName + " disables Back");
                Assert.IsFalse(locked.NextEnabled, lockName + " disables Next");
            }
            var complete = new LessonControlState {Valid = true, Index = 3, Complete = true, HintAvailable = true, HighlightAvailable = true, BackAvailable = true, NextAvailable = true, Passed = true};
            Assert.IsFalse(complete.HintEnabled); Assert.IsFalse(complete.HighlightEnabled); Assert.IsFalse(complete.BackEnabled); Assert.IsFalse(complete.NextEnabled);
            var blocked = new LessonControlState {Valid = true, Index = 0, PrerequisiteBlocked = true, HintAvailable = true, HighlightAvailable = true, BackAvailable = true, NextAvailable = true, Passed = true};
            Assert.IsFalse(blocked.HintEnabled); Assert.IsFalse(blocked.HighlightEnabled); Assert.IsFalse(blocked.BackEnabled); Assert.IsFalse(blocked.NextEnabled);
        }

        [Test]
        public void LessonControlCallbacksRevalidateStaleStateAndNeverAutoRevealHintOrCompleteReview()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires the graphical Editor test session used by the existing window regressions.");
            string oldDev = Lessons.ActiveDeveloper;
            string dev = "v1371-stable-stale-" + Guid.NewGuid().ToString("N");
            string profile = null, tempPath = null;
            var targets = new List<GameObject>();
            DestroyStudyWindows();
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                string targetName = "V1371StaleTarget_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string missingName = targetName + "_missing";
                var target = new GameObject(targetName);
                targets.Add(target);
                string assetPath = "Assets/Editor/Tests/TutorV1371StableControlsRegression.cs";
                string packId = "v1371-stable-stale-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var pack = StablePack(packId, targetName, missingName, assetPath);
                Lessons.SetTemporary(pack);
                var activePack = Lessons.FindPack(packId);
                Assert.IsFalse(Lessons.ProgressFor(activePack).hint, "Creating the lesson must not reveal a hint automatically.");

                var initial = Lessons.CaptureLessonControls();
                Assert.IsTrue(initial.Valid);
                Assert.IsTrue(initial.HintEnabled);
                Assert.IsTrue(initial.HighlightEnabled);
                Assert.IsFalse(initial.BackEnabled);
                Assert.IsTrue(initial.NextEnabled);

                Assert.IsTrue(Lessons.TryInvokeLessonControl(initial, "lessons.hint"));
                Assert.IsTrue(Lessons.ProgressFor(activePack).hint);
                Assert.IsFalse(Lessons.TryInvokeLessonControl(initial, "lessons.hint"), "A stale hint click after reveal must be ignored.");

                var hintNow = Lessons.CaptureLessonControls();
                Assert.IsFalse(hintNow.HintEnabled);
                Assert.IsFalse(Lessons.TryInvokeLessonControl(hintNow, "lessons.hint"));

                var highlightSnapshot = Lessons.CaptureLessonControls();
                UnityEngine.Object.DestroyImmediate(target);
                target = new GameObject(targetName);
                targets.Add(target);
                Assert.IsFalse(Lessons.TryInvokeLessonControl(highlightSnapshot, "lessons.highlight"), "A stale highlight click must ignore a replaced target instance.");

                var nextSnapshot = Lessons.CaptureLessonControls();
                UnityEngine.Object.DestroyImmediate(target);
                target = null;
                Assert.IsFalse(Lessons.TryInvokeLessonControl(nextSnapshot, "lessons.next"), "Next must revalidate a requirement that regressed.");
                Assert.AreEqual(0, Lessons.ProgressFor(activePack).index);

                target = new GameObject(targetName);
                targets.Add(target);
                var firstBack = Lessons.CaptureLessonControls();
                Assert.IsFalse(Lessons.TryInvokeLessonControl(firstBack, "lessons.back"));

                var progress = Lessons.ProgressFor(activePack);
                progress.index = 1;
                progress.hint = false;
                Lessons.SaveProgress();
                var propertyState = Lessons.CaptureLessonControls();
                Assert.IsTrue(propertyState.HighlightEnabled, "Property steps expose the generic object Highlight action.");
                Assert.IsFalse(propertyState.HintEnabled);
                Assert.IsTrue(propertyState.BackEnabled);
                var backSnapshot = propertyState;
                progress.index = 0;
                Lessons.SaveProgress();
                Assert.IsFalse(Lessons.TryInvokeLessonControl(backSnapshot, "lessons.back"), "A stale Back click from another index must be ignored.");
                Assert.AreEqual(0, Lessons.ProgressFor(activePack).index);

                progress = Lessons.ProgressFor(activePack);
                progress.index = 3;
                progress.hint = false;
                Lessons.SaveProgress();
                var reviewState = Lessons.CaptureLessonControls();
                Assert.IsTrue(reviewState.ReviewCheckpoint);
                Assert.IsFalse(reviewState.Passed);
                Assert.IsTrue(reviewState.NextEnabled, "Review Next starts explicit confirmation.");
                Assert.IsFalse(reviewState.HighlightEnabled);
                Assert.IsTrue(Lessons.TryInvokeLessonControl(reviewState, "lessons.next"));
                Assert.IsTrue(Lessons.ConfirmationPending);
                Assert.AreEqual(3, Lessons.ProgressFor(activePack).index, "Review confirmation must never auto-complete.");
                Assert.IsFalse(Lessons.TryInvokeLessonControl(reviewState, "lessons.next"), "A resting Next click while confirmation is pending must be ignored.");
                var pendingState = Lessons.CaptureLessonControls();
                Assert.IsFalse(pendingState.NextEnabled);
                Assert.IsFalse(pendingState.BackEnabled);
                Assert.IsFalse(pendingState.HintEnabled);
                Assert.IsFalse(pendingState.HighlightEnabled);
                Assert.IsTrue(Lessons.ConfirmPendingReview());
                Assert.AreEqual(4, Lessons.ProgressFor(activePack).index);

                // Active lesson change invalidates a previously captured click.
                progress = Lessons.ProgressFor(activePack);
                progress.index = 0;
                progress.hint = false;
                Lessons.SaveProgress();
                var beforeSwitch = Lessons.CaptureLessonControls();
                string otherId = "v1371-stable-other-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                Lessons.SetTemporary(StablePack(otherId, targetName, missingName, assetPath));
                var otherPack = Lessons.FindPack(otherId);
                Assert.IsFalse(Lessons.TryInvokeLessonControl(beforeSwitch, "lessons.next"));
                Assert.AreEqual(0, Lessons.ProgressFor(otherPack).index);
                Assert.IsFalse(Lessons.TryInvokeLessonControl(beforeSwitch, "lessons.highlight"));

                // Switching learner profile invalidates the snapshot too.
                var otherSnapshot = Lessons.CaptureLessonControls();
                Lessons.UseDeveloper(dev + "-b");
                Assert.IsFalse(Lessons.TryInvokeLessonControl(otherSnapshot, "lessons.next"));
                Assert.IsFalse(Lessons.TemporaryActive);
            }
            finally
            {
                try { if(Lessons.CloseConfirmationPending || Lessons.ConfirmationPending) Lessons.CancelPendingUi(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                foreach(var go in targets) if(go != null) UnityEngine.Object.DestroyImmediate(go);
                DestroyStudyWindows();
            }
        }

        [Test]
        public void ActualStudyWindowKeepsFourLessonControlsStableAcrossStatesWidthsAndScales()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphical Editor to paint actual EditorWindow layout.");
            int oldScale = TutorLearningPanel.TextScalePercent;
            int oldDirection = TutorLearningPanel.RightToLeftOverride;
            string oldDev = Lessons.ActiveDeveloper;
            string dev = "v1371-stable-geometry-" + Guid.NewGuid().ToString("N");
            string profile = null, tempPath = null;
            var targets = new List<GameObject>();
            DestroyStudyWindows();
            StudyWindow study = null;
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                study = StudyWindow.ShowView(true);
                Assert.IsNotNull(study);
                string assetPath = "Assets/Editor/Tests/TutorV1371StableControlsRegression.cs";
                var configs = new[] {(width: 882f, scale: 100, rtl: false), (width: 420f, scale: 100, rtl: true), (width: 360f, scale: 100, rtl: false), (width: 360f, scale: 175, rtl: false)};
                int configIndex = 0;
                foreach(var config in configs)
                {
                    string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
                    string targetName = "V1371GeomTarget_" + suffix;
                    string missingName = "V1371GeomMissing_" + suffix;
                    var target = new GameObject(targetName);
                    targets.Add(target);
                    string packId = "v1371-stable-geom-" + suffix;
                    var pack = StablePack(packId, targetName, missingName, assetPath);
                    TutorLearningPanel.TextScalePercent = config.scale;
                    TutorLearningPanel.RightToLeftOverride = config.rtl ? TutorLearningPanel.DirectionRightToLeft : TutorLearningPanel.DirectionLeftToRight;
                    Lessons.SetTemporary(pack);
                    var activePack = Lessons.FindPack(packId);
                    var progress = Lessons.ProgressFor(activePack);
                    progress.index = 0;
                    progress.hint = false;
                    Lessons.SaveProgress();

                    study.position = new Rect(80f, 80f, config.width, 760f);
                    RepaintNow(study);
                    var initialRecords = Records();
                    var baseline = ToolbarRecords(initialRecords);
                    AssertToolbarOrder(baseline);
                    foreach(var button in baseline.Values) Assert.LessOrEqual(button.Rect.xMax, config.width - 10f, "Toolbar stays inside window width");
                    Assert.IsTrue(baseline["lessons.hint"].Enabled, "Hint available on first step");
                    Assert.IsTrue(baseline["lessons.highlight"].Enabled, "Object highlight available");
                    Assert.IsFalse(baseline["lessons.back"].Enabled, "Back disabled on first step");
                    Assert.AreEqual("Next", baseline["lessons.next"].Label, "Next label is always Next");
                    Assert.IsTrue(baseline["lessons.next"].Enabled, "Passed first step enables Next");
                    var step0Label = initialRecords.FirstOrDefault(r => r.Kind == "label" && r.Text == pack.steps[0].text);
                    Assert.IsNotNull(step0Label, "First step instruction is rendered in the body");
                    foreach(var button in baseline.Values) Assert.GreaterOrEqual(button.Rect.y, step0Label.Rect.yMax, "Toolbar must sit above the scrolling step body");
                    Assert.IsFalse(initialRecords.Any(r => r.Kind == "label" && r.Text.StartsWith("Hint:")), "Hint must not be revealed automatically.");

                    // Revealed hint: same slots/rects, Hint disabled, hint text below the step.
                    progress = Lessons.ProgressFor(activePack);
                    progress.hint = true;
                    Lessons.SaveProgress();
                    RepaintNow(study);
                    var revealedRecords = Records();
                    AssertToolbarStable(baseline, revealedRecords, "revealed-hint");
                    Assert.IsFalse(ToolbarRecords(revealedRecords)["lessons.hint"].Enabled);
                    Assert.IsTrue(revealedRecords.Any(r => r.Kind == "label" && r.Text.StartsWith("Hint:")), "Requested hint appears in the body.");
                    Assert.IsTrue(revealedRecords.Any(r => r.Kind == "button" && r.Id == "lessons.hint"), "Hint toolbar slot must never be removed.");
                    var hintLabel = revealedRecords.First(r => r.Kind == "label" && r.Text.StartsWith("Hint:"));
                    Assert.GreaterOrEqual(hintLabel.Rect.y, step0Label.Rect.yMax, "Hint appears below the step.");
                    var scrollField = typeof(Lessons).GetField("scroll", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                    Assert.IsNotNull(scrollField, "Lesson scroll state field must exist for fixed-header verification.");
                    scrollField.SetValue(null, new Vector2(0f, 180f));
                    RepaintNow(study);
                    var scrolledRecords = Records();
                    AssertToolbarStable(baseline, scrolledRecords, "scrolled-body");
                    Assert.IsTrue(scrolledRecords.Any(r => r.Kind == "label" && r.Text.StartsWith("Hint:")), "Scrolled body still contains the requested hint.");
                    scrollField.SetValue(null, Vector2.zero);
                    RepaintNow(study);

                    // Requirement regresses: Next/Highlight disable without moving.
                    UnityEngine.Object.DestroyImmediate(target);
                    target = null;
                    RepaintNow(study);
                    var failedRecords = Records();
                    AssertToolbarStable(baseline, failedRecords, "failed-validation");
                    Assert.IsFalse(ToolbarRecords(failedRecords)["lessons.next"].Enabled, "Failed validation disables Next.");
                    Assert.IsFalse(ToolbarRecords(failedRecords)["lessons.highlight"].Enabled, "Missing target disables Highlight.");
                    target = new GameObject(targetName);
                    targets.Add(target);

                    // Property step: generic Highlight for the scene object, Back enabled.
                    progress = Lessons.ProgressFor(activePack);
                    progress.index = 1;
                    progress.hint = false;
                    Lessons.SaveProgress();
                    RepaintNow(study);
                    var propertyRecords = Records();
                    AssertToolbarStable(baseline, propertyRecords, "property");
                    var propertyToolbar = ToolbarRecords(propertyRecords);
                    Assert.IsTrue(propertyToolbar["lessons.highlight"].Enabled, "Property step highlights its unique object.");
                    Assert.IsFalse(propertyToolbar["lessons.hint"].Enabled, "No hint on property step.");
                    Assert.IsTrue(propertyToolbar["lessons.back"].Enabled, "Back enabled after first step.");
                    Assert.AreEqual(Lessons.Evaluate(pack.steps[1]).passed, propertyToolbar["lessons.next"].Enabled, "Next tracks genuine property validation.");

                    // Asset step: generic Highlight for the asset.
                    progress = Lessons.ProgressFor(activePack);
                    progress.index = 2;
                    progress.hint = false;
                    Lessons.SaveProgress();
                    RepaintNow(study);
                    var assetRecords = Records();
                    AssertToolbarStable(baseline, assetRecords, "asset");
                    var assetToolbar = ToolbarRecords(assetRecords);
                    Assert.IsTrue(assetToolbar["lessons.highlight"].Enabled, "Asset step highlights the asset.");
                    Assert.IsFalse(assetToolbar["lessons.hint"].Enabled);
                    Assert.AreEqual(Lessons.Evaluate(pack.steps[2]).passed, assetToolbar["lessons.next"].Enabled);

                    // Review checkpoint: Next stays enabled to request explicit confirmation; no request button replaces slots.
                    progress = Lessons.ProgressFor(activePack);
                    progress.index = 3;
                    progress.hint = false;
                    Lessons.SaveProgress();
                    RepaintNow(study);
                    var reviewRecords = Records();
                    AssertToolbarStable(baseline, reviewRecords, "review");
                    var reviewToolbar = ToolbarRecords(reviewRecords);
                    Assert.IsFalse(reviewToolbar["lessons.highlight"].Enabled, "Review has no highlight target.");
                    Assert.IsFalse(reviewToolbar["lessons.hint"].Enabled, "No hint on review step.");
                    Assert.IsTrue(reviewToolbar["lessons.back"].Enabled);
                    Assert.IsTrue(reviewToolbar["lessons.next"].Enabled, "Next initiates review confirmation.");
                    Assert.IsFalse(reviewRecords.Any(r => r.Kind == "button" && r.Id == "lessons.request-review"), "No separate review request button replaces Next.");
                    var reviewInstruction = reviewRecords.FirstOrDefault(r => r.Kind == "label" && r.Text == TutorLearningPanel.ReviewInstruction(pack, pack.steps[3]));
                    Assert.IsNotNull(reviewInstruction);
                    Assert.IsTrue(Lessons.RequestReviewCheckpointConfirmation(activePack, 3));
                    RepaintNow(study);
                    var pendingRecords = Records();
                    AssertToolbarStable(baseline, pendingRecords, "review-pending");
                    foreach(var button in ToolbarRecords(pendingRecords).Values) Assert.IsFalse(button.Enabled, "Pending confirmation disables toolbar actions without moving them.");
                    var confirmButton = ButtonRecord(pendingRecords, "lessons.confirm-review");
                    var cancelButton = ButtonRecord(pendingRecords, "lessons.cancel-review");
                    Assert.IsTrue(confirmButton.Enabled);
                    Assert.IsTrue(cancelButton.Enabled);
                    Assert.GreaterOrEqual(confirmButton.Rect.y, reviewInstruction.Rect.yMax, "Confirmation actions appear in the body, never over the toolbar.");
                    Assert.IsTrue(Lessons.CancelPendingConfirmation());

                    // Final failing step then passing step: Next label remains Next; final result is explained in body.
                    progress = Lessons.ProgressFor(activePack);
                    progress.index = 4;
                    progress.hint = false;
                    Lessons.SaveProgress();
                    RepaintNow(study);
                    var finalFailedRecords = Records();
                    AssertToolbarStable(baseline, finalFailedRecords, "final-failed");
                    var finalFailedToolbar = ToolbarRecords(finalFailedRecords);
                    Assert.IsFalse(finalFailedToolbar["lessons.next"].Enabled, "Final step still requires a passing requirement.");
                    Assert.IsFalse(finalFailedToolbar["lessons.highlight"].Enabled, "Missing final target disables Highlight.");
                    Assert.IsTrue(finalFailedToolbar["lessons.back"].Enabled);
                    Assert.AreEqual("Next", finalFailedToolbar["lessons.next"].Label);
                    Assert.IsFalse(finalFailedToolbar["lessons.next"].Label == "Finish");
                    Assert.IsTrue(finalFailedRecords.Any(r => r.Kind == "label" && r.Text == "Final step. Next finishes the lesson."), "Final step result is clearly indicated in the body.");
                    var missing = new GameObject(missingName);
                    targets.Add(missing);
                    RepaintNow(study);
                    var finalPassedRecords = Records();
                    AssertToolbarStable(baseline, finalPassedRecords, "final-passed");
                    Assert.IsTrue(ToolbarRecords(finalPassedRecords)["lessons.next"].Enabled);
                    Assert.AreEqual("Next", ToolbarRecords(finalPassedRecords)["lessons.next"].Label);

                    // Busy automation keeps the same geometry, disables the toolbar and offers the separate cancel control.
                    var driverField = typeof(TutorAutomation).GetField("driver", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                    Assert.IsNotNull(driverField, "Automation driver field must exist for busy-state layout verification.");
                    object previousDriver = driverField.GetValue(null);
                    try
                    {
                        var driverType = typeof(TutorAutomation).GetNestedType("Driver", System.Reflection.BindingFlags.NonPublic);
                        Assert.IsNotNull(driverType);
                        var busyDriver = Activator.CreateInstance(driverType, true);
                        driverType.GetField("active").SetValue(busyDriver, true);
                        driverField.SetValue(null, busyDriver);
                        RepaintNow(study);
                        var busyRecords = Records();
                        AssertToolbarStable(baseline, busyRecords, "busy");
                        foreach(var button in ToolbarRecords(busyRecords).Values) Assert.IsFalse(button.Enabled, "Busy automation disables lesson actions without moving them.");
                        Assert.IsTrue(busyRecords.Any(r => r.Kind == "status" && r.Text.Contains("An automated check is running.")));
                        Assert.IsTrue(ButtonRecord(busyRecords, "lessons.cancel-busy").Enabled, "Separate cancel action stays available while busy.");
                    }
                    finally
                    {
                        driverField.SetValue(null, previousDriver);
                    }
                    RepaintNow(study);
                    AssertToolbarStable(baseline, Records(), "after-busy");
                    var finalSnapshot = Lessons.CaptureLessonControls();
                    Assert.IsTrue(finalSnapshot.NextEnabled);
                    Assert.IsTrue(Lessons.TryInvokeLessonControl(finalSnapshot, "lessons.next"));
                    Assert.AreEqual(5, Lessons.ProgressFor(activePack).index);
                    RepaintNow(study);
                    var completeRecords = Records();
                    AssertToolbarStable(baseline, completeRecords, "complete");
                    foreach(var button in ToolbarRecords(completeRecords).Values) Assert.IsFalse(button.Enabled, "Completed lesson keeps the same four disabled slots.");
                    Assert.IsTrue(completeRecords.Any(r => r.Kind == "label" && r.Text == "Lesson complete"));
                    var practice = ButtonRecord(completeRecords, "lessons.practice-again");
                    Assert.IsTrue(practice.Enabled, "Practice again is a separate secondary control.");
                    Assert.Greater(practice.Rect.y, completeRecords.First(r => r.Kind == "label" && r.Text == "Lesson complete").Rect.y);

                    // Prerequisite block keeps the same disabled toolbar.
                    string blockedId = "v1371-stable-blocked-" + suffix;
                    var blockedPack = new Lessons.Pack
                    {
                        id = blockedId,
                        title = "Blocked stable controls lesson",
                        requires = "first-object",
                        steps = new[] {new Lessons.Step {text = "Blocked step", kind = "exists", target = targetName, hint = "Hidden while blocked"}}
                    };
                    Lessons.SetTemporary(blockedPack);
                    Assert.IsTrue(Lessons.PrerequisitePending(blockedPack), "Fixture requires an incomplete prerequisite.");
                    RepaintNow(study);
                    var blockedRecords = Records();
                    var blockedToolbar = ToolbarRecords(blockedRecords);
                    AssertToolbarOrder(blockedToolbar);
                    foreach(var button in blockedToolbar.Values) Assert.IsFalse(button.Enabled, "Prerequisite block retains disabled slots.");
                    Assert.IsTrue(blockedRecords.Any(r => r.Kind == "status" && r.Text.Contains("Complete \"Build a checkpoint\" first.")));
                    configIndex++;
                }
            }
            finally
            {
                try { if(Lessons.CloseConfirmationPending || Lessons.ConfirmationPending) Lessons.CancelPendingUi(); } catch { }
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                foreach(var go in targets) if(go != null) UnityEngine.Object.DestroyImmediate(go);
                try { typeof(Lessons).GetField("scroll", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.SetValue(null, Vector2.zero); } catch { }
                TutorLearningPanel.TextScalePercent = oldScale;
                TutorLearningPanel.RightToLeftOverride = oldDirection;
                DestroyStudyWindows();
            }
        }

        [Test]
        public void ActualSettingsDrawerWrapsAllTextWithoutClippingAtNarrowMaximumScaleAndRtl()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphical Editor to paint actual EditorWindow layout.");
            int oldScale = TutorLearningPanel.TextScalePercent;
            int oldDirection = TutorLearningPanel.RightToLeftOverride;
            string oldDev = Lessons.ActiveDeveloper;
            string dev = "v1371-stable-settings-" + Guid.NewGuid().ToString("N");
            string profile = null, tempPath = null;
            DestroyStudyWindows();
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                int maximumScale = 100;
                foreach(int step in AccessibilityScale.Steps) maximumScale = Math.Max(maximumScale, step);
                TutorLearningPanel.TextScalePercent = maximumScale;
                TutorLearningPanel.RightToLeftOverride = TutorLearningPanel.DirectionRightToLeft;
                int actualScale = TutorLearningPanel.TextScalePercent;
                var window = StudyWindow.ShowSettings();
                window.position = new Rect(80f, 80f, 360f, 760f);
                RepaintNow(window);
                string state = string.Join("\n", StudyWindow.StateItems());
                StringAssert.Contains("view=settings", state);
                var records = Records();
                var failures = new List<string>();
                int labelCount = 0;
                foreach(var record in records)
                {
                    if(record.Kind == "label" || record.Kind == "status" || record.Kind == "banner")
                    {
                        labelCount++;
                        float fontSize;
                        float required = ExpectedHeight(record.Text, record.Rect.width, record.Bold, record.Mini, true,
                            record.Kind == "banner", actualScale, true, out fontSize);
                        if(record.Rect.height + 0.5f < required)
                            failures.Add($"settings {record.Kind} height={record.Rect.height:F2} required={required:F2} text={record.Text.Substring(0, Math.Min(36, record.Text.Length))}");
                        if(record.Rect.width <= 1f || record.Rect.width > 336f + 1f)
                            failures.Add($"settings {record.Kind} width={record.Rect.width:F2} text={record.Text.Substring(0, Math.Min(36, record.Text.Length))}");
                    }
                }
                Assert.Greater(labelCount, 8, "Settings content must be rendered.");
                for(int i = 0; i < records.Count; i++)
                {
                    if(records[i].Kind != "label" && records[i].Kind != "status" && records[i].Kind != "banner") continue;
                    var next = records.Skip(i + 1).FirstOrDefault(r => r.Kind == "label" || r.Kind == "status" || r.Kind == "banner" || r.Kind == "button");
                    if(next != null && next.Rect.y + 0.5f < records[i].Rect.yMax)
                        failures.Add($"settings overlap after {records[i].Kind}: bottom={records[i].Rect.yMax:F2} nextTop={next.Rect.y:F2}");
                }
                var ids = records.Where(r => r.Kind == "button").Select(r => r.Id).ToList();
                CollectionAssert.Contains(ids, "settings.back");
                CollectionAssert.Contains(ids, "settings.text-size");
                CollectionAssert.Contains(ids, "settings.direction");
                CollectionAssert.Contains(ids, "settings.advanced-toggle");
                Assert.IsEmpty(failures, string.Join("\n", failures));
            }
            finally
            {
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                TutorLearningPanel.TextScalePercent = oldScale;
                TutorLearningPanel.RightToLeftOverride = oldDirection;
                DestroyStudyWindows();
            }
        }

        [Test]
        public void ActualWelcomeTextWrapsWithoutOverlapAtNarrowWidthsSupportedScalesAndRtl()
        {
            if(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphical Editor to paint actual EditorWindow layout.");
            int oldScale = TutorLearningPanel.TextScalePercent;
            int oldDirection = TutorLearningPanel.RightToLeftOverride;
            string oldDev = Lessons.ActiveDeveloper;
            string dev = "v1371-stable-welcome-" + Guid.NewGuid().ToString("N");
            string profile = null, tempPath = null;
            DestroyStudyWindows();
            try
            {
                Lessons.UseDeveloper(dev);
                profile = Lessons.ActiveDeveloperStorage;
                tempPath = Lessons.ActiveTemporaryStorage;
                var window = StudyWindow.ShowView(true);
                var failures = new List<string>();
                var scales = new List<int>(AccessibilityScale.Steps);
                foreach(float width in new[] {882f, 420f, 300f})
                foreach(int scale in scales)
                foreach(bool rtl in new[] {false, true})
                {
                    TutorLearningPanel.TextScalePercent = scale;
                    TutorLearningPanel.RightToLeftOverride = rtl ? TutorLearningPanel.DirectionRightToLeft : TutorLearningPanel.DirectionLeftToRight;
                    window.position = new Rect(80f, 80f, width, 360f);
                    RepaintNow(window);
                    var records = Records();
                    var paragraph = records.FirstOrDefault(r => r.Kind == "label" && r.Text.StartsWith("No lesson is active yet."));
                    var bottom = records.FirstOrDefault(r => r.Kind == "label" && r.Text.StartsWith("If you already have a lesson"));
                    var prompt = records.FirstOrDefault(r => r.Kind == "selectable");
                    if(paragraph == null || bottom == null)
                    {
                        failures.Add($"width={width} scale={scale} rtl={rtl}: welcome paragraphs missing");
                        continue;
                    }
                    foreach(var record in records.Where(r => r.Kind == "label" || r.Kind == "status" || r.Kind == "banner"))
                    {
                        float fontSize;
                        float required = ExpectedHeight(record.Text, record.Rect.width, record.Bold, record.Mini, true, record.Kind == "banner", scale, rtl, out fontSize);
                        if(record.Rect.height + 0.5f < required)
                            failures.Add($"width={width} scale={scale} rtl={rtl} {record.Kind} height={record.Rect.height:F2} required={required:F2} text={record.Text.Substring(0, Math.Min(30, record.Text.Length))}");
                    }
                    if(prompt != null)
                    {
                        float fontSize;
                        float required = ExpectedSelectableHeight(prompt.Text, prompt.Rect.width, scale, rtl, out fontSize);
                        if(prompt.Rect.height + 0.5f < required)
                            failures.Add($"width={width} scale={scale} rtl={rtl} selectable height={prompt.Rect.height:F2} required={required:F2}");
                    }
                    for(int i = 0; i < records.Count; i++)
                    {
                        if(records[i].Kind != "label" && records[i].Kind != "status" && records[i].Kind != "banner" && records[i].Kind != "selectable") continue;
                        var next = records.Skip(i + 1).FirstOrDefault(r => r.Kind == "label" || r.Kind == "status" || r.Kind == "banner" || r.Kind == "selectable" || r.Kind == "button");
                        if(next != null && next.Rect.y + 0.5f < records[i].Rect.yMax)
                            failures.Add($"width={width} scale={scale} rtl={rtl} overlap after {records[i].Kind}: bottom={records[i].Rect.yMax:F2} nextTop={next.Rect.y:F2}");
                    }
                    if(!records.Any(r => r.Kind == "button" && r.Id == "lessons.empty.library"))
                        failures.Add($"width={width} scale={scale} rtl={rtl}: welcome actions missing");
                }
                Assert.IsEmpty(failures, string.Join("\n", failures));
            }
            finally
            {
                try { Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(oldDev ?? ""); } catch { }
                DeleteFileSuffixes(profile);
                DeleteFileSuffixes(tempPath);
                TutorLearningPanel.TextScalePercent = oldScale;
                TutorLearningPanel.RightToLeftOverride = oldDirection;
                DestroyStudyWindows();
            }
        }

        private static float ExpectedSelectableHeight(string text, float width, int scale, bool rtl, out float fontSize)
        {
            var source = EditorStyles.textArea;
            int baseSize = source.fontSize > 0 ? source.fontSize : 12;
            fontSize = Mathf.Max(9f, Mathf.RoundToInt(baseSize * (scale / 100f)));
            var style = new GUIStyle(source)
            {
                fontSize = Mathf.RoundToInt(fontSize),
                wordWrap = true,
                richText = false
            };
            var plan = AccessibilityText.Plan(text, rtl);
            style.alignment = plan.Alignment == AccessibilityTextAlign.Right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            return style.CalcHeight(new GUIContent(plan.Text), Mathf.Max(1f, width));
        }
    }
}
