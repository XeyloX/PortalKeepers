using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("UnityTutor.EditModeTests")]

namespace TutorStudy
{
    internal sealed class TutorLayoutRecord
    {
        public string Kind;
        public string Id;
        public string Text;
        public string Label;
        public Rect Rect;
        public bool Enabled = true;
        public int FontSize;
        public bool Bold;
        public bool Mini;
        public bool Muted;
        public bool WordWrap = true;
    }

    // Per-window immediate-mode accessibility state. The keyboard model and
    // contrast/layout rules live in TutorAccessibilityModel for offline tests.
    public sealed class TutorAccessibilitySession
    {
        private readonly KeyboardFocusModel focus = new KeyboardFocusModel();
        private readonly InputModalityModel modality = new InputModalityModel();
        private readonly List<FocusItem> passItems = new List<FocusItem>();
        private readonly HashSet<string> passIds = new HashSet<string>(StringComparer.Ordinal);
        private string pendingFocus;
        private string activationId;
        private bool activationConsumed;
        private bool cancelRequested;

        public float WindowWidth { get; private set; } = 480f;
        public AccessibilityPalette Palette => AccessibilityTheme.Resolve(EditorGUIUtility.isProSkin, TutorLearningPanel.HighContrast);
        public int ScalePercent => TutorLearningPanel.TextScalePercent;
        public bool RightToLeft => TutorLearningPanel.RightToLeft;
        public float ContentWidth => AccessibilityLayout.UsableWidth(WindowWidth);
        public string FocusedId => focus.FocusedId;
        public bool CancelRequested => cancelRequested;
        public AccessibilityInputModality InputModality => modality.Modality;
        public bool IsKeyboardNavigation => modality.ShowKeyboardFocus;
        public bool ShouldDrawFocus(string control) => modality.ShouldDrawFocus(IsFocused(control), true);

        public void NotePointerInteraction()
        {
            modality.ObservePointer();
        }

        public void BeginFrame(float windowWidth, Event currentEvent)
        {
            WindowWidth = windowWidth > 0f && !float.IsNaN(windowWidth) && !float.IsInfinity(windowWidth) ? windowWidth : 480f;
            passItems.Clear();
            passIds.Clear();
            pendingFocus = null;
            activationId = null;
            activationConsumed = false;
            cancelRequested = false;

            if(currentEvent != null)
            {
                switch(currentEvent.type)
                {
                    case EventType.MouseMove:
                    case EventType.MouseDown:
                    case EventType.MouseDrag:
                    case EventType.MouseUp:
                    case EventType.ScrollWheel:
                        modality.ObservePointer();
                        break;
                }
            }

            string nativeFocus = GUI.GetNameOfFocusedControl();
            if(!string.IsNullOrEmpty(nativeFocus)) focus.Focus(nativeFocus);

            if(currentEvent == null || currentEvent.type != EventType.KeyDown) return;
            switch(currentEvent.keyCode)
            {
                case KeyCode.Tab:
                    modality.ObserveKeyboardNavigation();
                    pendingFocus = focus.Move(currentEvent.shift ? FocusMove.Previous : FocusMove.Next);
                    currentEvent.Use();
                    break;
                case KeyCode.DownArrow:
                case KeyCode.RightArrow:
                    modality.ObserveKeyboardNavigation();
                    pendingFocus = focus.Move(FocusMove.Next);
                    currentEvent.Use();
                    break;
                case KeyCode.UpArrow:
                case KeyCode.LeftArrow:
                    modality.ObserveKeyboardNavigation();
                    pendingFocus = focus.Move(FocusMove.Previous);
                    currentEvent.Use();
                    break;
                case KeyCode.Home:
                    modality.ObserveKeyboardNavigation();
                    pendingFocus = focus.Move(FocusMove.First);
                    currentEvent.Use();
                    break;
                case KeyCode.End:
                    modality.ObserveKeyboardNavigation();
                    pendingFocus = focus.Move(FocusMove.Last);
                    currentEvent.Use();
                    break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Space:
                    modality.ObserveKeyboardNavigation();
                    if(!string.IsNullOrEmpty(focus.FocusedId))
                    {
                        activationId = focus.FocusedId;
                        currentEvent.Use();
                    }
                    break;
                case KeyCode.Escape:
                    modality.ObserveKeyboardNavigation();
                    cancelRequested = true;
                    currentEvent.Use();
                    break;
            }
        }

        public bool RegisterControl(string control, string label)
        {
            if(string.IsNullOrEmpty(control)) return false;
            if(passIds.Add(control)) passItems.Add(new FocusItem {Id = control, Label = label ?? control, Enabled = true});
            if(activationConsumed || string.IsNullOrEmpty(activationId) || !string.Equals(activationId, control, StringComparison.Ordinal)) return false;
            activationConsumed = true;
            focus.Focus(control);
            return true;
        }

        public void FocusControl(string control)
        {
            if(focus.Focus(control)) pendingFocus = control;
        }

        public bool IsFocused(string control) => string.Equals(focus.FocusedId, control, StringComparison.Ordinal);

        public bool ConsumeCancel()
        {
            bool value = cancelRequested;
            cancelRequested = false;
            return value;
        }

        public void EndFrame()
        {
            focus.SetItems(passItems);
            if(!string.IsNullOrEmpty(pendingFocus) && string.Equals(focus.FocusedId, pendingFocus, StringComparison.Ordinal))
                GUI.FocusControl(pendingFocus);
            pendingFocus = null;
            activationId = null;
            activationConsumed = false;
            cancelRequested = false;
        }
    }

    public sealed class TutorAccessibilityButton
    {
        public string Id;
        public string Label;
        public bool Enabled = true;
        public bool Selected;
        public bool Toolbar;
        public Action OnClick;
    }

    public static class TutorAccessibilityUI
    {
        private const float ScrollViewGutter = 16f;
        private static TutorAccessibilitySession active;
        private static int scrollDepth;
        private static float layoutInset;
        private static readonly Dictionary<int, Texture2D> solidTextures = new Dictionary<int, Texture2D>();
        internal static readonly List<TutorLayoutRecord> LastFrame = new List<TutorLayoutRecord>();
        public static TutorAccessibilitySession Active => active;

        public static void Begin(TutorAccessibilitySession session, float windowWidth)
        {
            active = session;
            scrollDepth = 0;
            layoutInset = 0f;
            LastFrame.Clear();
            if(session != null) session.BeginFrame(windowWidth, Event.current);
        }

        public static Vector2 BeginScrollView(Vector2 scroll, params GUILayoutOption[] options)
        {
            scrollDepth++;
            return EditorGUILayout.BeginScrollView(scroll, options);
        }

        public static void EndScrollView()
        {
            EditorGUILayout.EndScrollView();
            scrollDepth = Mathf.Max(0, scrollDepth - 1);
        }

        public static void End(TutorAccessibilitySession session)
        {
            if(session != null) session.EndFrame();
            if(ReferenceEquals(active, session)) active = null;
        }

        public static void Label(TutorAccessibilitySession session, string text, bool bold = false, bool mini = false, bool muted = false, bool wrap = true, float width = 0f)
        {
            var palette = PaletteFor(session);
            var plan = AccessibilityText.Plan(text, TutorLearningPanel.RightToLeft);
            var source = bold ? EditorStyles.boldLabel : (mini ? EditorStyles.miniLabel : EditorStyles.label);
            var style = TextStyle(source, ScaleFor(session), muted ? palette.MutedText : palette.Text, wrap, plan.Alignment);
            style.clipping = TextClipping.Clip;
            style.margin = new RectOffset(0, 0, 0, 0);
            style.padding = new RectOffset(0, 0, 0, 0);
            var content = new GUIContent(plan.Text);
            float minHeight = Mathf.Max(mini ? 15f : 18f, style.fontSize + 5f);
            float targetWidth = width > 0f ? width : AccessibleWidth(session);
            float height = WrappedHeight(style, content, targetWidth, minHeight, wrap);
            Rect rect = width > 0f
                ? GUILayoutUtility.GetRect(content, style, GUILayout.Width(targetWidth), GUILayout.Height(height))
                : wrap
                    ? GUILayoutUtility.GetRect(content, style, GUILayout.Width(targetWidth), GUILayout.Height(height))
                    : GUILayoutUtility.GetRect(content, style, GUILayout.ExpandWidth(false), GUILayout.Height(height));
            RecordLayout("label", null, plan.Text, text, rect, true, style.fontSize, bold, mini, muted, wrap);
            if(Event.current != null && Event.current.type == EventType.Repaint)
                GUI.Label(rect, content, style);
        }

        // Subtle, theme-aware frame around the actual task. It is purely
        // visual: no control, focus stop, or extra label is added.
        public static void TaskPanelBegin(TutorAccessibilitySession session)
        {
            var palette = PaletteFor(session);
            layoutInset += AccessibilityLayout.TaskPanelPadding * 2f;
            var style = new GUIStyle
            {
                normal = { background = SolidTexture(palette.TaskPanelBackground) },
                border = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(
                    Mathf.RoundToInt(AccessibilityLayout.TaskPanelPadding),
                    Mathf.RoundToInt(AccessibilityLayout.TaskPanelPadding),
                    Mathf.RoundToInt(AccessibilityLayout.TaskPanelVerticalPadding),
                    Mathf.RoundToInt(AccessibilityLayout.TaskPanelVerticalPadding)),
                overflow = new RectOffset(0, 0, 0, 0),
                clipping = TextClipping.Clip,
                wordWrap = false,
                stretchWidth = true,
                stretchHeight = false
            };
            GUILayout.BeginVertical(style, GUILayout.ExpandWidth(true));
        }

        public static void TaskPanelEnd(TutorAccessibilitySession session)
        {
            var palette = PaletteFor(session);
            GUILayout.EndVertical();
            Rect rect = GUILayoutUtility.GetLastRect();
            layoutInset = Mathf.Max(0f, layoutInset - AccessibilityLayout.TaskPanelPadding * 2f);
            if(Event.current != null && Event.current.type == EventType.Repaint)
                DrawBorder(rect, ToColor(palette.TaskPanelBorder), 1f);
            RecordLayout("panel", "lesson.task", "", "Task panel", rect, true, 0, false, false, false, true);
        }

        public static void TaskHeading(TutorAccessibilitySession session, string text)
        {
            var palette = PaletteFor(session);
            var plan = AccessibilityText.Plan(text, TutorLearningPanel.RightToLeft);
            int bodyFontSize = AccessibilityLayout.BodyFontSize(ScaleFor(session));
            int headingFontSize = AccessibilityLayout.TaskHeadingFontSize(bodyFontSize);
            var style = TextStyle(EditorStyles.boldLabel, ScaleFor(session), palette.Text, true, plan.Alignment);
            style.fontSize = headingFontSize;
            style.clipping = TextClipping.Clip;
            style.margin = new RectOffset(0, 0, 0, 0);
            style.padding = new RectOffset(0, 0, 0, 0);
            var content = new GUIContent(plan.Text);
            float minHeight = Mathf.Max(18f, headingFontSize + 5f);
            float targetWidth = AccessibleWidth(session);
            float height = WrappedHeight(style, content, targetWidth, minHeight, true);
            Rect rect = GUILayoutUtility.GetRect(content, style, GUILayout.Width(targetWidth), GUILayout.Height(height));
            RecordLayout("label", null, plan.Text, text, rect, true, headingFontSize, true, false, false, true);
            if(Event.current != null && Event.current.type == EventType.Repaint)
                GUI.Label(rect, content, style);
        }

        public static void Status(TutorAccessibilitySession session, AccessibleStatus status, float width = 0f)
        {
            if(status == null) return;
            var palette = PaletteFor(session);
            var plan = AccessibilityText.Plan(AccessibilityStatusPresentation.Text(status), TutorLearningPanel.RightToLeft);
            var style = TextStyle(EditorStyles.label, ScaleFor(session), palette.Text, true, plan.Alignment);
            style.clipping = TextClipping.Clip;
            style.padding = new RectOffset(0, 0, 0, 0);
            style.margin = new RectOffset(0, 0, 0, 0);
            var content = new GUIContent(plan.Text);
            float minHeight = Mathf.Max(18f, style.fontSize + 5f);
            float targetWidth = width > 0f ? width : AccessibleWidth(session);
            float height = WrappedHeight(style, content, targetWidth, minHeight, true);
            Rect rect = width > 0f
                ? GUILayoutUtility.GetRect(content, style, GUILayout.Width(targetWidth), GUILayout.Height(height))
                : GUILayoutUtility.GetRect(content, style, GUILayout.Width(targetWidth), GUILayout.Height(height));
            RecordLayout("status", null, plan.Text, AccessibilityStatusPresentation.Text(status), rect, true, style.fontSize, false, false, false, true);
            if(Event.current != null && Event.current.type == EventType.Repaint)
                GUI.Label(rect, content, style);
        }

        public static void SelectableText(TutorAccessibilitySession session, string text, float minHeight = 72f)
        {
            var palette = PaletteFor(session);
            var plan = AccessibilityText.Plan(text, TutorLearningPanel.RightToLeft);
            var style = TextStyle(EditorStyles.textArea, ScaleFor(session), palette.Text, true, plan.Alignment);
            style.clipping = TextClipping.Clip;
            var content = new GUIContent(plan.Text);
            float targetWidth = AccessibleWidth(session);
            float height = WrappedHeight(style, content, targetWidth, minHeight, true);
            EditorGUILayout.SelectableLabel(plan.Text, style, GUILayout.Width(targetWidth), GUILayout.Height(height));
            Rect rect = GUILayoutUtility.GetLastRect();
            RecordLayout("selectable", null, plan.Text, text, rect, true, style.fontSize, false, false, false, true);
        }

        public static void Progress(TutorAccessibilitySession session, int index, int total)
        {
            if(total <= 0) return;
            var palette = PaletteFor(session);
            int current = Mathf.Clamp(index, 0, total - 1);
            Label(session, (current + 1).ToString() + " of " + total.ToString(), mini: true, muted: true);
            float trackWidth = Mathf.Max(1f, AccessibleWidth(session));
            Rect track = GUILayoutUtility.GetRect(0f, 3f, GUILayout.Width(trackWidth), GUILayout.Height(3f));
            if(Event.current != null && Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(track, ToColor(palette.ButtonBackground));
                float fraction = (current + 1f) / total;
                float fillWidth = Mathf.Max(2f, track.width * Mathf.Clamp01(fraction));
                float fillX = TutorLearningPanel.RightToLeft ? track.x + track.width - fillWidth : track.x;
                EditorGUI.DrawRect(new Rect(fillX, track.y, fillWidth, track.height), ToColor(palette.Accent));
            }
            GUILayout.Space(2f);
        }

        public static void Divider(TutorAccessibilitySession session)
        {
            var palette = PaletteFor(session);
            GUILayout.Space(2f);
            float dividerWidth = Mathf.Max(1f, AccessibleWidth(session));
            Rect rect = GUILayoutUtility.GetRect(0f, 1f, GUILayout.Width(dividerWidth), GUILayout.Height(1f));
            if(Event.current != null && Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(rect, ToColor(palette.ButtonBackground));
            GUILayout.Space(4f);
        }

        public static void Banner(TutorAccessibilitySession session, AccessibleStatus status, float width = 0f)
        {
            if(status == null) return;
            if(status.Tone == AccessibilityTone.Neutral || status.Tone == AccessibilityTone.Info || status.Tone == AccessibilityTone.Success)
            {
                Status(session, status, width);
                return;
            }
            var palette = PaletteFor(session);
            AccessibilityColor foreground;
            AccessibilityColor background;
            switch(status.Tone)
            {
                case AccessibilityTone.Success:
                    foreground = palette.SuccessText; background = palette.SuccessBackground; break;
                case AccessibilityTone.Warning:
                    foreground = palette.WarningText; background = palette.WarningBackground; break;
                case AccessibilityTone.Error:
                    foreground = palette.ErrorText; background = palette.ErrorBackground; break;
                case AccessibilityTone.Info:
                    foreground = palette.InfoText; background = palette.InfoBackground; break;
                default:
                    foreground = palette.Text; background = palette.Panel; break;
            }
            var plan = AccessibilityText.Plan(status.DisplayText, TutorLearningPanel.RightToLeft);
            var style = TextStyle(EditorStyles.label, ScaleFor(session), foreground, true, plan.Alignment);
            style.clipping = TextClipping.Clip;
            style.padding = new RectOffset(8, 8, 6, 6);
            style.margin = new RectOffset(0, 0, 0, 0);
            var content = new GUIContent(plan.Text);
            float targetWidth = width > 0f ? width : AccessibleWidth(session);
            float height = WrappedHeight(style, content, targetWidth, 26f, true);
            Rect rect = width > 0f
                ? GUILayoutUtility.GetRect(content, style, GUILayout.Width(targetWidth), GUILayout.Height(height))
                : GUILayoutUtility.GetRect(content, style, GUILayout.Width(targetWidth), GUILayout.Height(height));
            RecordLayout("banner", null, plan.Text, AccessibilityStatusPresentation.Text(status), rect, true, style.fontSize, false, false, false, true);
            if(Event.current == null || Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(rect, ToColor(background));
            DrawBorder(rect, ToColor(foreground), 1f);
            GUI.Label(rect, content, style);
        }

        public static bool Button(TutorAccessibilitySession session, string id, string label, bool enabled = true, bool selected = false, bool toolbar = false, bool fullWidth = false, float fixedWidth = 0f, bool tab = false, float fixedHeight = 0f)
        {
            if(string.IsNullOrEmpty(id)) throw new ArgumentException("Accessible button id is required.", nameof(id));
            var palette = PaletteFor(session);
            var plan = AccessibilityText.Plan(label ?? "", TutorLearningPanel.RightToLeft);
            AccessibilityButtonRole role = tab ? AccessibilityButtonRole.Tab : (toolbar ? AccessibilityButtonRole.Secondary : AccessibilityButtonRole.Primary);
            var style = ButtonStyle(palette, ScaleFor(session), role, enabled, selected, plan.Alignment);
            var content = new GUIContent(plan.Text);
            string control = ControlName(id);
            float width;
            if(fullWidth) width = fixedWidth > 0f ? fixedWidth : AvailableWidth(session);
            else if(fixedWidth > 0f) width = fixedWidth;
            else width = Mathf.Min(NaturalButtonWidth(style, content), Mathf.Max(80f, AvailableWidth(session)));
            width = Mathf.Max(1f, width);
            float height = fixedHeight > 0f ? fixedHeight : ButtonHeight(style, content, width);
            bool clicked;
            if(enabled) GUI.SetNextControlName(control);
            using(new EditorGUI.DisabledScope(!enabled))
            {
                clicked = GUILayout.Button(content, style, GUILayout.Width(width), GUILayout.Height(height));
            }
            if(clicked && session != null) session.NotePointerInteraction();
            bool keyActivated = enabled && session != null && session.RegisterControl(control, label ?? "");
            bool activated = enabled && (clicked || keyActivated);
            if(activated && session != null) session.FocusControl(control);
            Rect rect = GUILayoutUtility.GetLastRect();
            RecordLayout("button", id, plan.Text, label ?? "", rect, enabled, style.fontSize, selected, false, false, true);
            if(Event.current != null && Event.current.type == EventType.Repaint)
            {
                var borderVisual = AccessibilityButtonVisual.Resolve(palette, role, enabled, selected, false, false);
                DrawBorder(rect, ToColor(borderVisual.Border), 1f);
                if(selected)
                {
                    float underline = palette.HighContrast ? 3f : 2f;
                    EditorGUI.DrawRect(new Rect(rect.x + 2f, rect.y + rect.height - underline, Mathf.Max(0f, rect.width - 4f), underline), ToColor(palette.Accent));
                }
                if(enabled && session != null && session.ShouldDrawFocus(control))
                    DrawFocusRing(rect, ToColor(palette.FocusRing), palette.HighContrast ? 2f : 1.5f);
            }
            return activated;
        }

        public static void ButtonRow(TutorAccessibilitySession session, IList<TutorAccessibilityButton> buttons, bool stackWhenNarrow = true, float gap = 6f)
        {
            if(buttons == null || buttons.Count == 0) return;
            var palette = PaletteFor(session);
            int scale = ScaleFor(session);
            float available = AccessibleWidth(session);
            float usable = Mathf.Max(80f, available);
            var natural = new float[buttons.Count];
            for(int i = 0; i < buttons.Count; i++)
            {
                var button = buttons[i];
                if(button == null) { natural[i] = 80f; continue; }
                string label = button.Label ?? "";
                var plan = AccessibilityText.Plan(label, TutorLearningPanel.RightToLeft);
                var role = button.Toolbar ? AccessibilityButtonRole.Secondary : AccessibilityButtonRole.Primary;
                var style = ButtonStyle(palette, scale, role, true, button.Selected, plan.Alignment);
                natural[i] = Mathf.Min(usable, Mathf.Max(64f, NaturalButtonWidth(style, new GUIContent(plan.Text))));
            }
            var rows = AccessibilityLayout.ComputeRows(usable, natural, gap, stackWhenNarrow);
            foreach(var row in rows)
            {
                float rowHeight = 0f;
                for(int k = 0; k < row.Indices.Length; k++)
                {
                    var button = buttons[row.Indices[k]];
                    if(button == null) continue;
                    rowHeight = Mathf.Max(rowHeight, MeasureButtonHeight(palette, scale, button, row.Widths[k]));
                }
                if(rowHeight <= 0f) rowHeight = 28f;
                GUILayout.BeginHorizontal();
                try
                {
                    if(TutorLearningPanel.RightToLeft && row.Width < usable - 0.5f) GUILayout.FlexibleSpace();
                    for(int k = 0; k < row.Indices.Length; k++)
                    {
                        if(k > 0) GUILayout.Space(gap);
                        var button = buttons[row.Indices[k]];
                        if(button == null) continue;
                        if(Button(session, button.Id, button.Label, button.Enabled, button.Selected, button.Toolbar, false, row.Widths[k], false, rowHeight) && button.OnClick != null)
                            button.OnClick();
                    }
                }
                finally
                {
                    GUILayout.EndHorizontal();
                }
            }
        }

        // Fixed four-slot lesson toolbar. The same four controls reserve the
        // same geometry for the entire active lesson; callers only change
        // Enabled, never the button list or labels.
        public static void LessonToolbar(TutorAccessibilitySession session, IList<TutorAccessibilityButton> buttons)
        {
            if(buttons == null || buttons.Count == 0) return;
            if(buttons.Count != 4)
            {
                ButtonRow(session, buttons, false, 6f);
                return;
            }
            var palette = PaletteFor(session);
            int scale = ScaleFor(session);
            float available = AccessibleWidth(session);
            var rows = AccessibilityLayout.ComputeLessonToolbar(available, scale, 6f);
            for(int r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                float rowHeight = 0f;
                for(int k = 0; k < row.Indices.Length; k++)
                {
                    var button = buttons[row.Indices[k]];
                    if(button == null) continue;
                    rowHeight = Mathf.Max(rowHeight, MeasureButtonHeight(palette, scale, button, row.Widths[k]));
                }
                if(rowHeight <= 0f) rowHeight = 28f;
                if(r > 0) GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                try
                {
                    for(int k = 0; k < row.Indices.Length; k++)
                    {
                        if(k > 0) GUILayout.Space(6f);
                        var button = buttons[row.Indices[k]];
                        if(button == null) continue;
                        if(Button(session, button.Id, button.Label, button.Enabled, button.Selected, button.Toolbar, false, row.Widths[k], false, rowHeight) && button.OnClick != null)
                            button.OnClick();
                    }
                }
                finally
                {
                    GUILayout.EndHorizontal();
                }
            }
        }

        public static void TabRow(TutorAccessibilitySession session, IList<TutorAccessibilityButton> buttons, float gap = 6f)
        {
            if(buttons == null || buttons.Count == 0) return;
            var palette = PaletteFor(session);
            int scale = ScaleFor(session);
            float available = AccessibleWidth(session);
            float usable = Mathf.Max(80f, available);
            var rows = AccessibilityLayout.ComputeTabs(usable, buttons.Count, gap);
            foreach(var row in rows)
            {
                float rowHeight = 0f;
                for(int k = 0; k < row.Indices.Length; k++)
                {
                    var button = buttons[row.Indices[k]];
                    if(button == null) continue;
                    var plan = AccessibilityText.Plan(button.Label ?? "", TutorLearningPanel.RightToLeft);
                    var style = ButtonStyle(palette, scale, AccessibilityButtonRole.Tab, true, button.Selected, plan.Alignment);
                    rowHeight = Mathf.Max(rowHeight, ButtonHeight(style, new GUIContent(plan.Text), row.Widths[k]));
                }
                if(rowHeight <= 0f) rowHeight = 28f;
                GUILayout.BeginHorizontal();
                try
                {
                    for(int k = 0; k < row.Indices.Length; k++)
                    {
                        if(k > 0) GUILayout.Space(gap);
                        var button = buttons[row.Indices[k]];
                        if(button == null) continue;
                        if(Button(session, button.Id, button.Label, button.Enabled, button.Selected, false, false, row.Widths[k], true, rowHeight) && button.OnClick != null)
                            button.OnClick();
                    }
                }
                finally
                {
                    GUILayout.EndHorizontal();
                }
            }
        }

        private static AccessibilityPalette PaletteFor(TutorAccessibilitySession session) => session != null ? session.Palette : AccessibilityTheme.Resolve(EditorGUIUtility.isProSkin, TutorLearningPanel.HighContrast);
        private static int ScaleFor(TutorAccessibilitySession session) => session != null ? session.ScalePercent : TutorLearningPanel.TextScalePercent;
        private static float ContentWidthFor(TutorAccessibilitySession session) => session != null ? session.ContentWidth : AccessibilityLayout.UsableWidth(480f);
        private static string ControlName(string id) => "TutorStudy.A11y." + id;

        private static float AccessibleWidth(TutorAccessibilitySession session)
        {
            if(scrollDepth > 0)
            {
                // A scroll view reserves a scrollbar gutter. Derive the width
                // from the window content instead of allocating a full-width
                // probe inside the scroll content, which would itself create a
                // horizontal scrollbar.
                return Mathf.Max(80f, ContentWidthFor(session) - ScrollViewGutter * scrollDepth - layoutInset);
            }
            Rect probe = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.Height(0f));
            if(probe.width > 1f && !float.IsNaN(probe.width) && !float.IsInfinity(probe.width))
                return Mathf.Max(80f, probe.width - layoutInset);
            return Mathf.Max(80f, ContentWidthFor(session) - layoutInset);
        }

        private static float AvailableWidth(TutorAccessibilitySession session) => AccessibleWidth(session);

        private static float NaturalButtonWidth(GUIStyle style, GUIContent content) => Mathf.Ceil(style.CalcSize(content).x) + 2f;

        private static float WrappedHeight(GUIStyle style, GUIContent content, float width, float minHeight, bool wrap)
        {
            float safeWidth = Mathf.Max(1f, width);
            float measured = style.CalcHeight(content, safeWidth);
            if(float.IsNaN(measured) || float.IsInfinity(measured) || measured <= 0f) measured = minHeight;
            if(wrap) measured = Mathf.Ceil(measured);
            return Mathf.Max(minHeight, measured);
        }

        private static float ButtonHeight(GUIStyle style, GUIContent content, float width)
        {
            float minHeight = Mathf.Max(28f, style.fontSize + 16f);
            return WrappedHeight(style, content, width, minHeight, true);
        }

        private static void RecordLayout(string kind, string id, string text, string label, Rect rect, bool enabled, int fontSize, bool bold, bool mini, bool muted, bool wordWrap)
        {
            LastFrame.Add(new TutorLayoutRecord
            {
                Kind = kind,
                Id = id,
                Text = text ?? "",
                Label = label ?? "",
                Rect = rect,
                Enabled = enabled,
                FontSize = fontSize,
                Bold = bold,
                Mini = mini,
                Muted = muted,
                WordWrap = wordWrap
            });
        }

        private static float MeasureButtonHeight(AccessibilityPalette palette, int scale, TutorAccessibilityButton button, float width)
        {
            var plan = AccessibilityText.Plan(button.Label ?? "", TutorLearningPanel.RightToLeft);
            var role = button.Toolbar ? AccessibilityButtonRole.Secondary : AccessibilityButtonRole.Primary;
            var style = ButtonStyle(palette, scale, role, true, button.Selected, plan.Alignment);
            return ButtonHeight(style, new GUIContent(plan.Text), width);
        }

        private static GUIStyle TextStyle(GUIStyle source, int scalePercent, AccessibilityColor color, bool wrap, AccessibilityTextAlign alignment)
        {
            int baseSize = source.fontSize > 0 ? source.fontSize : 12;
            int fontSize = Mathf.Max(9, Mathf.RoundToInt(baseSize * (scalePercent / 100f)));
            var style = new GUIStyle(source)
            {
                fontSize = fontSize,
                wordWrap = wrap,
                richText = false,
                alignment = alignment == AccessibilityTextAlign.Right ? TextAnchor.UpperRight : TextAnchor.UpperLeft
            };
            var textColor = ToColor(color);
            style.normal.textColor = textColor;
            style.hover.textColor = textColor;
            style.active.textColor = textColor;
            style.focused.textColor = textColor;
            return style;
        }

        private static GUIStyle ButtonStyle(AccessibilityPalette palette, int scalePercent, AccessibilityButtonRole role, bool enabled, bool selected, AccessibilityTextAlign alignment)
        {
            var style = new GUIStyle(EditorStyles.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * (scalePercent / 100f))),
                wordWrap = true,
                richText = false,
                alignment = alignment == AccessibilityTextAlign.Right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft,
                padding = role == AccessibilityButtonRole.Tab ? new RectOffset(8, 8, 3, 3) : new RectOffset(12, 12, 4, 4),
                margin = new RectOffset(0, 0, 0, 0),
                border = new RectOffset(0, 0, 0, 0),
                overflow = new RectOffset(0, 0, 0, 0),
                clipping = TextClipping.Clip,
                fontStyle = selected ? FontStyle.Bold : FontStyle.Normal,
                imagePosition = ImagePosition.TextOnly,
                fixedWidth = 0f,
                fixedHeight = 0f,
                stretchWidth = false,
                stretchHeight = false
            };
            var normal = AccessibilityButtonVisual.Resolve(palette, role, enabled, selected, false, false);
            var hover = AccessibilityButtonVisual.Resolve(palette, role, enabled, selected, true, false);
            var active = AccessibilityButtonVisual.Resolve(palette, role, enabled, selected, false, true);
            AssignState(style.normal, normal);
            AssignState(style.hover, hover);
            AssignState(style.active, active);
            AssignState(style.focused, normal);
            AssignState(style.onNormal, normal);
            AssignState(style.onHover, hover);
            AssignState(style.onActive, active);
            AssignState(style.onFocused, normal);
            return style;
        }

        private static void AssignState(GUIStyleState state, AccessibilityButtonVisuals visual)
        {
            state.background = SolidTexture(visual.Background);
            state.scaledBackgrounds = null;
            state.textColor = ToColor(visual.Text);
        }

        private static Texture2D SolidTexture(AccessibilityColor color)
        {
            int key = (color.R << 16) | (color.G << 8) | color.B;
            if(solidTextures.TryGetValue(key, out Texture2D existing) && existing != null)
                return existing;
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                name = "TutorButton" + color.ToHex(),
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixel(0, 0, new Color32(color.R, color.G, color.B, 255));
            texture.Apply();
            solidTextures[key] = texture;
            return texture;
        }

        private static Color ToColor(AccessibilityColor color) => new Color32(color.R, color.G, color.B, 255);

        private static void DrawBorder(Rect rect, Color color, float thickness)
        {
            if(rect.width <= 0f || rect.height <= 0f || thickness <= 0f) return;
            float horizontal = Mathf.Min(thickness, rect.height * 0.5f);
            float vertical = Mathf.Min(thickness, rect.width * 0.5f);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, horizontal), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + rect.height - horizontal, rect.width, horizontal), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, vertical, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.x + rect.width - vertical, rect.y, vertical, rect.height), color);
        }

        private static void DrawFocusRing(Rect rect, Color color, float thickness)
        {
            DrawBorder(rect, color, thickness);
        }
    }
}
