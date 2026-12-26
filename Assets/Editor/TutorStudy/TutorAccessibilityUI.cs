using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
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
        private static TutorAccessibilitySession active;
        public static TutorAccessibilitySession Active => active;

        public static void Begin(TutorAccessibilitySession session, float windowWidth)
        {
            active = session;
            if(session != null) session.BeginFrame(windowWidth, Event.current);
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
            if(width > 0f) GUILayout.Label(new GUIContent(plan.Text), style, GUILayout.Width(width));
            else GUILayout.Label(new GUIContent(plan.Text), style);
        }

        public static void Status(TutorAccessibilitySession session, AccessibleStatus status, float width = 0f)
        {
            if(status == null) return;
            var palette = PaletteFor(session);
            var plan = AccessibilityText.Plan(AccessibilityStatusPresentation.Text(status), TutorLearningPanel.RightToLeft);
            var style = TextStyle(EditorStyles.label, ScaleFor(session), palette.Text, true, plan.Alignment);
            style.clipping = TextClipping.Clip;
            style.padding = new RectOffset(0, 0, 0, 0);
            float available = width > 0f ? width : ContentWidthFor(session);
            float height = Mathf.Max(18f, style.CalcHeight(new GUIContent(plan.Text), Mathf.Max(40f, available)) + 2f);
            Rect rect = GUILayoutUtility.GetRect(0f, height, GUILayout.ExpandWidth(true));
            if(Event.current != null && Event.current.type == EventType.Repaint)
                GUI.Label(rect, plan.Text, style);
        }

        public static void Progress(TutorAccessibilitySession session, int index, int total)
        {
            if(total <= 0) return;
            var palette = PaletteFor(session);
            int current = Mathf.Clamp(index, 0, total - 1);
            Label(session, (current + 1).ToString() + " of " + total.ToString(), mini: true, muted: true);
            Rect track = GUILayoutUtility.GetRect(0f, 3f, GUILayout.ExpandWidth(true), GUILayout.Height(3f));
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
            Rect rect = GUILayoutUtility.GetRect(0f, 1f, GUILayout.ExpandWidth(true), GUILayout.Height(1f));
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
            style.padding = new RectOffset(0, 0, 0, 0);
            float available = width > 0f ? width : ContentWidthFor(session);
            float inner = Mathf.Max(40f, available - 16f);
            float height = Mathf.Max(26f, style.CalcHeight(new GUIContent(plan.Text), inner) + 12f);
            Rect rect = GUILayoutUtility.GetRect(0f, height, GUILayout.ExpandWidth(true));
            if(Event.current == null || Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(rect, ToColor(background));
            DrawBorder(rect, ToColor(foreground), 1f);
            Rect textRect = new Rect(rect.x + 8f, rect.y + 6f, Mathf.Max(20f, rect.width - 16f), Mathf.Max(10f, rect.height - 12f));
            GUI.Label(textRect, plan.Text, style);
        }

        public static bool Button(TutorAccessibilitySession session, string id, string label, bool enabled = true, bool selected = false, bool toolbar = false, bool fullWidth = false, float fixedWidth = 0f)
        {
            if(string.IsNullOrEmpty(id)) throw new ArgumentException("Accessible button id is required.", nameof(id));
            var palette = PaletteFor(session);
            var plan = AccessibilityText.Plan(label ?? "", TutorLearningPanel.RightToLeft);
            var source = toolbar ? EditorStyles.toolbarButton : GUI.skin.button;
            var style = ButtonStyle(source, palette, ScaleFor(session), enabled, selected, plan.Alignment);
            string control = ControlName(id);
            float minHeight = Mathf.Max(24f, style.fontSize + 12f);
            bool clicked;
            if(enabled) GUI.SetNextControlName(control);
            using(new EditorGUI.DisabledScope(!enabled))
            {
                if(fullWidth)
                    clicked = GUILayout.Button(new GUIContent(plan.Text), style, GUILayout.ExpandWidth(true), GUILayout.MinHeight(minHeight));
                else if(fixedWidth > 0f)
                    clicked = GUILayout.Button(new GUIContent(plan.Text), style, GUILayout.Width(fixedWidth), GUILayout.MinHeight(minHeight));
                else
                    clicked = GUILayout.Button(new GUIContent(plan.Text), style, GUILayout.ExpandWidth(false), GUILayout.MinHeight(minHeight));
            }
            if(clicked && session != null) session.NotePointerInteraction();
            bool keyActivated = enabled && session != null && session.RegisterControl(control, label ?? "");
            bool activated = enabled && (clicked || keyActivated);
            if(activated && session != null) session.FocusControl(control);
            Rect rect = GUILayoutUtility.GetLastRect();
            if(Event.current != null && Event.current.type == EventType.Repaint)
            {
                if(palette.HighContrast) DrawBorder(rect, ToColor(enabled ? palette.Border : palette.ButtonDisabledText), 1f);
                if(selected)
                {
                    float underline = palette.HighContrast ? 3f : 2f;
                    EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + rect.height - underline, Mathf.Max(0f, rect.width - 2f), underline), ToColor(palette.Accent));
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
            var measure = ButtonStyle(GUI.skin.button, palette, scale, true, false, AccessibilityTextAlign.Left);
            float contentWidth = ContentWidthFor(session);
            float usable = Mathf.Max(80f, contentWidth - 12f);
            var natural = new float[buttons.Count];
            for(int i = 0; i < buttons.Count; i++)
            {
                string label = buttons[i]?.Label ?? "";
                var plan = AccessibilityText.Plan(label, TutorLearningPanel.RightToLeft);
                float width = measure.CalcSize(new GUIContent(plan.Text)).x + 26f;
                natural[i] = Mathf.Min(Mathf.Max(64f, width), usable);
            }
            var rows = AccessibilityLayout.ComputeRows(usable, natural, gap, stackWhenNarrow);
            foreach(var row in rows)
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    for(int k = 0; k < row.Indices.Length; k++)
                    {
                        int index = row.Indices[k];
                        var button = buttons[index];
                        if(button == null) continue;
                        if(Button(session, button.Id, button.Label, button.Enabled, button.Selected, button.Toolbar, false, row.Widths[k]) && button.OnClick != null)
                            button.OnClick();
                    }
                }
            }
        }

        private static AccessibilityPalette PaletteFor(TutorAccessibilitySession session) => session != null ? session.Palette : AccessibilityTheme.Resolve(EditorGUIUtility.isProSkin, TutorLearningPanel.HighContrast);
        private static int ScaleFor(TutorAccessibilitySession session) => session != null ? session.ScalePercent : TutorLearningPanel.TextScalePercent;
        private static float ContentWidthFor(TutorAccessibilitySession session) => session != null ? session.ContentWidth : AccessibilityLayout.UsableWidth(480f);
        private static string ControlName(string id) => "TutorStudy.A11y." + id;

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

        private static GUIStyle ButtonStyle(GUIStyle source, AccessibilityPalette palette, int scalePercent, bool enabled, bool selected, AccessibilityTextAlign alignment)
        {
            int baseSize = source.fontSize > 0 ? source.fontSize : 12;
            int fontSize = Mathf.Max(10, Mathf.RoundToInt(baseSize * (scalePercent / 100f)));
            var style = new GUIStyle(source)
            {
                fontSize = fontSize,
                wordWrap = true,
                richText = false,
                alignment = alignment == AccessibilityTextAlign.Right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft
            };
            var textColor = ToColor(enabled ? palette.ButtonText : palette.ButtonDisabledText);
            style.normal.textColor = textColor;
            style.hover.textColor = textColor;
            style.active.textColor = textColor;
            style.focused.textColor = textColor;
            style.onNormal.textColor = textColor;
            style.onHover.textColor = textColor;
            style.onActive.textColor = textColor;
            style.onFocused.textColor = textColor;
            style.focused.background = style.normal.background;
            style.focused.scaledBackgrounds = style.normal.scaledBackgrounds;
            style.onFocused.background = style.onNormal.background;
            style.onFocused.scaledBackgrounds = style.onNormal.scaledBackgrounds;
            if(selected) style.fontStyle = FontStyle.Bold;
            return style;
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
