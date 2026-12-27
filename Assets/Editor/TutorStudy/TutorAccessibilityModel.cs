using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TutorStudy
{
    // Pure accessibility model shared by the IMGUI layer and offline tests.
    // It intentionally has no UnityEditor or UnityEngine dependency.
    public static class AccessibilityScale
    {
        public static readonly int[] Steps = {100, 125, 150, 175};

        public static int Normalize(int requested)
        {
            int clamped = Math.Max(Steps[0], Math.Min(Steps[Steps.Length - 1], requested));
            int nearest = Steps[0];
            int best = int.MaxValue;
            foreach(int step in Steps)
            {
                int distance = Math.Abs(step - clamped);
                if(distance < best || (distance == best && step > nearest))
                {
                    best = distance;
                    nearest = step;
                }
            }
            return nearest;
        }

        public static int Next(int current)
        {
            int normalized = Normalize(current);
            int index = Array.IndexOf(Steps, normalized);
            return Steps[(index + 1) % Steps.Length];
        }

        public static int FromLegacyLargeText(bool largeText) => largeText ? 125 : 100;
    }

    public struct AccessibilityColor : IEquatable<AccessibilityColor>
    {
        public readonly byte R;
        public readonly byte G;
        public readonly byte B;

        public AccessibilityColor(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }

        public string ToHex() => string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", R, G, B);

        public double RelativeLuminance
        {
            get
            {
                double r = Linear(R / 255.0);
                double g = Linear(G / 255.0);
                double b = Linear(B / 255.0);
                return 0.2126 * r + 0.7152 * g + 0.0722 * b;
            }
        }

        private static double Linear(double channel)
        {
            return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }

        public static double ContrastRatio(AccessibilityColor first, AccessibilityColor second)
        {
            double a = first.RelativeLuminance;
            double b = second.RelativeLuminance;
            double lighter = Math.Max(a, b);
            double darker = Math.Min(a, b);
            return (lighter + 0.05) / (darker + 0.05);
        }

        public bool Equals(AccessibilityColor other) => R == other.R && G == other.G && B == other.B;
        public override bool Equals(object obj) => obj is AccessibilityColor other && Equals(other);
        public override int GetHashCode() => (R << 16) | (G << 8) | B;
        public override string ToString() => ToHex();
    }

    public sealed class AccessibilityPalette
    {
        public bool IsDark { get; internal set; }
        public bool HighContrast { get; internal set; }
        public AccessibilityColor Background { get; internal set; }
        public AccessibilityColor Panel { get; internal set; }
        public AccessibilityColor TaskPanelBackground { get; internal set; }
        public AccessibilityColor TaskPanelBorder { get; internal set; }
        public AccessibilityColor Text { get; internal set; }
        public AccessibilityColor MutedText { get; internal set; }
        public AccessibilityColor Accent { get; internal set; }
        public AccessibilityColor OnAccent { get; internal set; }
        public AccessibilityColor ButtonBackground { get; internal set; }
        public AccessibilityColor ButtonText { get; internal set; }
        public AccessibilityColor ButtonDisabledText { get; internal set; }
        public AccessibilityColor Border { get; internal set; }
        public AccessibilityColor FocusRing { get; internal set; }
        public AccessibilityColor SuccessText { get; internal set; }
        public AccessibilityColor SuccessBackground { get; internal set; }
        public AccessibilityColor WarningText { get; internal set; }
        public AccessibilityColor WarningBackground { get; internal set; }
        public AccessibilityColor ErrorText { get; internal set; }
        public AccessibilityColor ErrorBackground { get; internal set; }
        public AccessibilityColor InfoText { get; internal set; }
        public AccessibilityColor InfoBackground { get; internal set; }
    }

    public static class AccessibilityTheme
    {
        public static AccessibilityPalette Resolve(bool editorDarkSkin, bool highContrast)
        {
            if(highContrast)
                return editorDarkSkin ? HighContrastDark() : HighContrastLight();
            return editorDarkSkin ? Dark() : Light();
        }

        private static AccessibilityPalette Dark()
        {
            return new AccessibilityPalette
            {
                IsDark = true,
                Background = Color(0x1E, 0x1E, 0x1E),
                Panel = Color(0x25, 0x25, 0x26),
                TaskPanelBackground = Color(0x26, 0x26, 0x26),
                TaskPanelBorder = Color(0x4A, 0x4A, 0x4A),
                Text = Color(0xEC, 0xEC, 0xEC),
                MutedText = Color(0xC4, 0xC4, 0xC4),
                Accent = Color(0xC8, 0xC8, 0xC8),
                OnAccent = Color(0x11, 0x11, 0x11),
                ButtonBackground = Color(0x33, 0x33, 0x37),
                ButtonText = Color(0xFF, 0xFF, 0xFF),
                ButtonDisabledText = Color(0x9A, 0x9A, 0x9A),
                Border = Color(0x6C, 0x6C, 0x6C),
                FocusRing = Color(0xE0, 0xE0, 0xE0),
                SuccessText = Color(0xC8, 0xE6, 0xC9),
                SuccessBackground = Color(0x22, 0x33, 0x22),
                WarningText = Color(0xF1, 0xDD, 0xB5),
                WarningBackground = Color(0x3A, 0x30, 0x20),
                ErrorText = Color(0xF2, 0xC8, 0xC8),
                ErrorBackground = Color(0x3D, 0x22, 0x22),
                InfoText = Color(0xD5, 0xDE, 0xE8),
                InfoBackground = Color(0x28, 0x32, 0x3B)
            };
        }

        private static AccessibilityPalette Light()
        {
            return new AccessibilityPalette
            {
                IsDark = false,
                Background = Color(0xF5, 0xF5, 0xF5),
                Panel = Color(0xFF, 0xFF, 0xFF),
                TaskPanelBackground = Color(0xFF, 0xFF, 0xFF),
                TaskPanelBorder = Color(0xC9, 0xC9, 0xC9),
                Text = Color(0x1A, 0x1A, 0x1A),
                MutedText = Color(0x4A, 0x4A, 0x4A),
                Accent = Color(0x3A, 0x3A, 0x3A),
                OnAccent = Color(0xFF, 0xFF, 0xFF),
                ButtonBackground = Color(0xE8, 0xE8, 0xE8),
                ButtonText = Color(0x1A, 0x1A, 0x1A),
                ButtonDisabledText = Color(0x66, 0x66, 0x66),
                Border = Color(0x76, 0x76, 0x76),
                FocusRing = Color(0x1A, 0x1A, 0x1A),
                SuccessText = Color(0x1B, 0x4D, 0x24),
                SuccessBackground = Color(0xE4, 0xF0, 0xE4),
                WarningText = Color(0x5A, 0x3D, 0x00),
                WarningBackground = Color(0xF5, 0xEC, 0xD8),
                ErrorText = Color(0x6E, 0x1C, 0x1C),
                ErrorBackground = Color(0xF3, 0xE2, 0xE2),
                InfoText = Color(0x33, 0x41, 0x4D),
                InfoBackground = Color(0xE7, 0xED, 0xF2)
            };
        }

        private static AccessibilityPalette HighContrastDark()
        {
            return new AccessibilityPalette
            {
                IsDark = true,
                HighContrast = true,
                Background = Color(0x00, 0x00, 0x00),
                Panel = Color(0x00, 0x00, 0x00),
                TaskPanelBackground = Color(0x00, 0x00, 0x00),
                TaskPanelBorder = Color(0xFF, 0xFF, 0xFF),
                Text = Color(0xFF, 0xFF, 0xFF),
                MutedText = Color(0xFF, 0xFF, 0xFF),
                Accent = Color(0x00, 0xFF, 0xFF),
                OnAccent = Color(0x00, 0x00, 0x00),
                ButtonBackground = Color(0x00, 0x00, 0x00),
                ButtonText = Color(0xFF, 0xFF, 0xFF),
                ButtonDisabledText = Color(0xC8, 0xC8, 0xC8),
                Border = Color(0xFF, 0xFF, 0xFF),
                FocusRing = Color(0xFF, 0xFF, 0x00),
                SuccessText = Color(0xFF, 0xFF, 0xFF),
                SuccessBackground = Color(0x00, 0x52, 0x00),
                WarningText = Color(0xFF, 0xFF, 0xFF),
                WarningBackground = Color(0x5C, 0x3B, 0x00),
                ErrorText = Color(0xFF, 0xFF, 0xFF),
                ErrorBackground = Color(0x7A, 0x00, 0x00),
                InfoText = Color(0xFF, 0xFF, 0xFF),
                InfoBackground = Color(0x00, 0x3F, 0x73)
            };
        }

        private static AccessibilityPalette HighContrastLight()
        {
            return new AccessibilityPalette
            {
                IsDark = false,
                HighContrast = true,
                Background = Color(0xFF, 0xFF, 0xFF),
                Panel = Color(0xFF, 0xFF, 0xFF),
                TaskPanelBackground = Color(0xFF, 0xFF, 0xFF),
                TaskPanelBorder = Color(0x00, 0x00, 0x00),
                Text = Color(0x00, 0x00, 0x00),
                MutedText = Color(0x00, 0x00, 0x00),
                Accent = Color(0x00, 0x00, 0xAA),
                OnAccent = Color(0xFF, 0xFF, 0xFF),
                ButtonBackground = Color(0xFF, 0xFF, 0xFF),
                ButtonText = Color(0x00, 0x00, 0x00),
                ButtonDisabledText = Color(0x44, 0x44, 0x44),
                Border = Color(0x00, 0x00, 0x00),
                FocusRing = Color(0x00, 0x00, 0x00),
                SuccessText = Color(0xFF, 0xFF, 0xFF),
                SuccessBackground = Color(0x00, 0x52, 0x00),
                WarningText = Color(0xFF, 0xFF, 0xFF),
                WarningBackground = Color(0x5C, 0x3B, 0x00),
                ErrorText = Color(0xFF, 0xFF, 0xFF),
                ErrorBackground = Color(0x7A, 0x00, 0x00),
                InfoText = Color(0xFF, 0xFF, 0xFF),
                InfoBackground = Color(0x00, 0x3F, 0x73)
            };
        }

        private static AccessibilityColor Color(byte r, byte g, byte b) => new AccessibilityColor(r, g, b);
    }

    public enum AccessibilityButtonRole
    {
        Primary,
        Secondary,
        Tab
    }

    public sealed class AccessibilityButtonVisuals
    {
        public AccessibilityColor Background { get; internal set; }
        public AccessibilityColor Text { get; internal set; }
        public AccessibilityColor Border { get; internal set; }
        public bool SelectedUnderline { get; internal set; }
    }

    // Pure button-state colors shared by IMGUI and offline contrast/layout tests.
    public static class AccessibilityButtonVisual
    {
        public static AccessibilityButtonVisuals Resolve(AccessibilityPalette palette, AccessibilityButtonRole role, bool enabled, bool selected, bool hovered, bool pressed)
        {
            if(palette == null) throw new ArgumentNullException(nameof(palette));
            if(!enabled)
            {
                return new AccessibilityButtonVisuals
                {
                    Background = Mix(palette.ButtonBackground, palette.Background, 0.35f),
                    Text = palette.ButtonDisabledText,
                    Border = Mix(palette.Border, palette.Background, 0.35f),
                    SelectedUnderline = false
                };
            }
            AccessibilityColor normal = palette.ButtonBackground;
            if(!palette.HighContrast && !selected)
            {
                if(role == AccessibilityButtonRole.Secondary)
                    normal = Mix(normal, palette.Background, 0.45f);
                else if(role == AccessibilityButtonRole.Tab)
                    normal = Mix(normal, palette.Background, 0.55f);
            }
            if(!palette.HighContrast && selected && role == AccessibilityButtonRole.Tab)
                normal = Mix(palette.ButtonBackground, palette.Background, 0.30f);
            AccessibilityColor background = pressed ? Mix(normal, palette.Text, 0.24f) :
                hovered ? Mix(normal, palette.Text, 0.12f) : normal;
            return new AccessibilityButtonVisuals
            {
                Background = background,
                Text = palette.ButtonText,
                Border = palette.Border,
                SelectedUnderline = selected
            };
        }

        private static AccessibilityColor Mix(AccessibilityColor first, AccessibilityColor second, float amount)
        {
            float t = Math.Max(0f, Math.Min(1f, amount));
            return new AccessibilityColor(
                (byte)Math.Round(first.R + (second.R - first.R) * t),
                (byte)Math.Round(first.G + (second.G - first.G) * t),
                (byte)Math.Round(first.B + (second.B - first.B) * t));
        }
    }

    public enum StudyView
    {
        Lessons,
        Review,
        Settings
    }

    // Serialized by StudyWindow so the current view and the return target survive
    // domain reload without creating a second Settings window.
    [Serializable]
    public sealed class StudyNavigationState
    {
        public bool lessons = true;
        public bool settingsView;

        public StudyView View => settingsView ? StudyView.Settings : (lessons ? StudyView.Lessons : StudyView.Review);
        public StudyView ReturnView => lessons ? StudyView.Lessons : StudyView.Review;
        public string ViewName => View == StudyView.Settings ? "settings" : View == StudyView.Lessons ? "lessons" : "review";
        public string ReturnLabel => ReturnView == StudyView.Lessons ? "Back to Lesson" : "Back to Review";
        public bool IsSelected(StudyView view) => View == view;

        public bool Select(StudyView view)
        {
            StudyView previous = View;
            if(view == StudyView.Settings)
            {
                settingsView = true;
            }
            else
            {
                settingsView = false;
                lessons = view == StudyView.Lessons;
            }
            return View != previous;
        }

        public bool ReturnToPrevious()
        {
            if(!settingsView) return false;
            settingsView = false;
            return true;
        }
    }

    public enum AccessibilityTone
    {
        Neutral,
        Info,
        Success,
        Warning,
        Error
    }

    public sealed class AccessibleStatus
    {
        public AccessibilityTone Tone { get; private set; }
        public string Symbol { get; private set; }
        public string Label { get; private set; }
        public string Message { get; private set; }
        public string DisplayText => string.IsNullOrEmpty(Message)
            ? Symbol + " " + Label
            : Symbol + " " + Label + ": " + Message;

        private AccessibleStatus() { }

        public static AccessibleStatus Create(AccessibilityTone tone, string message)
        {
            string symbol;
            string label;
            switch(tone)
            {
                case AccessibilityTone.Success: symbol = "✓"; label = "Verified"; break;
                case AccessibilityTone.Warning: symbol = "!"; label = "Attention"; break;
                case AccessibilityTone.Error: symbol = "×"; label = "Error"; break;
                case AccessibilityTone.Info: symbol = "i"; label = "Info"; break;
                default: symbol = "•"; label = "Status"; break;
            }
            return new AccessibleStatus { Tone = tone, Symbol = symbol, Label = label, Message = message ?? "" };
        }
    }

    public static class AccessibilityStatusPresentation
    {
        public static string Glyph(AccessibleStatus status)
        {
            if(status == null) return "";
            switch(status.Tone)
            {
                case AccessibilityTone.Success: return "✓";
                case AccessibilityTone.Warning: return "!";
                case AccessibilityTone.Error: return "×";
                default: return "•";
            }
        }

        public static string Text(AccessibleStatus status)
        {
            if(status == null) return "";
            string message = string.IsNullOrWhiteSpace(status.Message) ? status.Label : status.Message;
            string glyph = Glyph(status);
            return string.IsNullOrEmpty(glyph) ? message : glyph + "  " + message;
        }
    }

    public enum AccessibilityInputModality
    {
        Pointer,
        Keyboard
    }

    public sealed class InputModalityModel
    {
        public AccessibilityInputModality Modality { get; private set; } = AccessibilityInputModality.Pointer;
        public bool ShowKeyboardFocus => Modality == AccessibilityInputModality.Keyboard;

        public void ObservePointer()
        {
            Modality = AccessibilityInputModality.Pointer;
        }

        public void ObserveKeyboardNavigation()
        {
            Modality = AccessibilityInputModality.Keyboard;
        }

        public bool ShouldDrawFocus(bool focused, bool enabled) => focused && enabled && ShowKeyboardFocus;
    }

    public sealed class LessonDetailsState
    {
        public bool Expanded { get; private set; }
        public string StepKey { get; private set; }

        public bool Sync(string packId, int index)
        {
            string next = (packId ?? "") + "|" + index.ToString(CultureInfo.InvariantCulture);
            bool changed = !string.Equals(StepKey, next, StringComparison.Ordinal);
            if(changed)
            {
                StepKey = next;
                Expanded = false;
            }
            return changed;
        }

        public bool Toggle()
        {
            Expanded = !Expanded;
            return Expanded;
        }

        public void Reset()
        {
            StepKey = null;
            Expanded = false;
        }
    }

    public sealed class ConfirmationModel
    {
        public bool Pending { get; private set; }
        public string Key { get; private set; }
        public string Message { get; private set; }
        public string LastNotice { get; private set; }

        public bool Request(string key, string message)
        {
            if(string.IsNullOrWhiteSpace(key)) return false;
            Pending = true;
            Key = key;
            Message = message ?? "";
            LastNotice = null;
            return true;
        }

        public bool Cancel()
        {
            if(!Pending) return false;
            Pending = false;
            Key = null;
            Message = "";
            LastNotice = "Cancelled. Progress and hints are unchanged.";
            return true;
        }

        public bool Confirm(string currentKey)
        {
            if(!Pending || !string.Equals(Key, currentKey, StringComparison.Ordinal)) return false;
            Pending = false;
            Key = null;
            Message = "";
            LastNotice = "Confirmed. The explicit action was applied.";
            return true;
        }

        public void Invalidate()
        {
            Pending = false;
            Key = null;
            Message = "";
        }
    }

    public enum AccessibilityTextAlign
    {
        Left,
        Right
    }

    public sealed class AccessibilityTextPlan
    {
        public string Text { get; internal set; }
        public AccessibilityTextAlign Alignment { get; internal set; }
        public bool HasRtl { get; internal set; }
        public bool CodeLike { get; internal set; }
        public bool RightToLeftLayout { get; internal set; }
    }

    public static class AccessibilityText
    {
        public const char LeftToRightIsolate = '\u2066';
        public const char PopDirectionalIsolate = '\u2069';

        public static bool ContainsRtl(string text)
        {
            if(string.IsNullOrEmpty(text)) return false;
            foreach(char c in text)
                if(IsRtl(c)) return true;
            return false;
        }

        public static bool IsCodeLike(string text)
        {
            if(string.IsNullOrWhiteSpace(text) || ContainsRtl(text)) return false;
            string trimmed = text.Trim();
            if(trimmed.StartsWith("Assets/", StringComparison.Ordinal) || trimmed.StartsWith("Packages/", StringComparison.Ordinal)) return true;
            bool hasLetterOrDigit = false;
            bool hasSpace = false;
            foreach(char c in trimmed)
            {
                if(char.IsWhiteSpace(c)) { hasSpace = true; continue; }
                if(c > 127) return false;
                if(char.IsLetterOrDigit(c)) { hasLetterOrDigit = true; continue; }
                if("_./\\:-+=()[]{}<>#@$%&*'\"`,;!?|~^".IndexOf(c) < 0) return false;
            }
            return hasLetterOrDigit && !hasSpace;
        }

        public static AccessibilityTextPlan Plan(string text, bool rightToLeftLayout)
        {
            string value = text ?? "";
            bool hasRtl = ContainsRtl(value);
            bool codeLike = IsCodeLike(value);
            var plan = new AccessibilityTextPlan
            {
                Text = hasRtl ? IsolateLtrRuns(value) : value,
                HasRtl = hasRtl,
                CodeLike = codeLike,
                RightToLeftLayout = rightToLeftLayout,
                Alignment = codeLike ? AccessibilityTextAlign.Left :
                    (rightToLeftLayout || hasRtl ? AccessibilityTextAlign.Right : AccessibilityTextAlign.Left)
            };
            return plan;
        }

        public static string FormatForDisplay(string text, bool rightToLeftLayout) => Plan(text, rightToLeftLayout).Text;

        public static string StripIsolates(string text)
        {
            if(string.IsNullOrEmpty(text)) return text ?? "";
            var builder = new StringBuilder(text.Length);
            foreach(char c in text)
                if(c != LeftToRightIsolate && c != PopDirectionalIsolate) builder.Append(c);
            return builder.ToString();
        }

        private static string IsolateLtrRuns(string value)
        {
            var builder = new StringBuilder(value.Length + 8);
            int i = 0;
            while(i < value.Length)
            {
                char c = value[i];
                if(c == '`')
                {
                    int close = value.IndexOf('`', i + 1);
                    if(close > i + 1)
                    {
                        builder.Append(LeftToRightIsolate);
                        builder.Append(value, i, close - i + 1);
                        builder.Append(PopDirectionalIsolate);
                        i = close + 1;
                        continue;
                    }
                }
                if(IsLtrCodeChar(c))
                {
                    int start = i;
                    bool hasLetterOrDigit = false;
                    while(i < value.Length && IsLtrCodeChar(value[i]))
                    {
                        if(char.IsLetterOrDigit(value[i])) hasLetterOrDigit = true;
                        i++;
                    }
                    if(hasLetterOrDigit)
                    {
                        int end = i;
                        while(end > start && ".,;:!?".IndexOf(value[end - 1]) >= 0) end--;
                        builder.Append(LeftToRightIsolate);
                        builder.Append(value, start, end - start);
                        builder.Append(PopDirectionalIsolate);
                        builder.Append(value, end, i - end);
                    }
                    else builder.Append(value, start, i - start);
                    continue;
                }
                builder.Append(c);
                i++;
            }
            return builder.ToString();
        }

        private static bool IsLtrCodeChar(char c)
        {
            if(c > 127) return false;
            return char.IsLetterOrDigit(c) || "_.-/\\:+()[]{}<>#@$%&*'\"=,;!?|~^".IndexOf(c) >= 0;
        }

        private static bool IsRtl(char c)
        {
            return (c >= '\u0590' && c <= '\u05FF') ||
                   (c >= '\u0600' && c <= '\u06FF') ||
                   (c >= '\u0750' && c <= '\u077F') ||
                   (c >= '\u08A0' && c <= '\u08FF') ||
                   (c >= '\uFB1D' && c <= '\uFDFF') ||
                   (c >= '\uFE70' && c <= '\uFEFF');
        }
    }

    public sealed class AccessibilityRow
    {
        public int[] Indices { get; internal set; }
        public float[] Widths { get; internal set; }
        public float Width { get; internal set; }
    }

    public static class AccessibilityLayout
    {
        public const float NarrowWidth = 420f;
        public const float StackBelowWidth = 300f;
        public const float DefaultGap = 8f;
        public const float TaskPanelPadding = 12f;
        public const float TaskPanelVerticalPadding = 10f;
        public const double TaskHeadingScale = 1.2;

        public static int BodyFontSize(int scalePercent)
        {
            int scale = scalePercent > 0 ? scalePercent : 100;
            return Math.Max(9, (int)Math.Round(12.0 * scale / 100.0, MidpointRounding.AwayFromZero));
        }

        // The task heading is the existing body face at ~1.15-1.25x, never a
        // display size, so it stays stable across 100/125/150/175% text scales.
        public static int TaskHeadingFontSize(int bodyFontSize)
        {
            int body = Math.Max(1, bodyFontSize);
            int scaled = (int)Math.Round(body * TaskHeadingScale, MidpointRounding.AwayFromZero);
            return Math.Max(body + 1, scaled);
        }

        public static bool IsNarrow(float windowWidth) => windowWidth > 0f && windowWidth < NarrowWidth;

        public static float UsableWidth(float windowWidth, float horizontalPadding = 24f)
        {
            if(float.IsNaN(windowWidth) || float.IsInfinity(windowWidth) || windowWidth <= 0f)
                return Math.Max(120f, 480f - horizontalPadding);
            return Math.Max(120f, windowWidth - horizontalPadding);
        }

        public static List<AccessibilityRow> ComputeRows(float availableWidth, float[] naturalWidths, float gap = DefaultGap, bool stackWhenNarrow = true)
        {
            var rows = new List<AccessibilityRow>();
            if(naturalWidths == null || naturalWidths.Length == 0) return rows;
            float available = float.IsNaN(availableWidth) || float.IsInfinity(availableWidth) || availableWidth <= 0f
                ? 320f
                : Math.Max(80f, availableWidth);
            float spacing = float.IsNaN(gap) || float.IsInfinity(gap) ? DefaultGap : Math.Max(0f, gap);
            if(stackWhenNarrow && available < StackBelowWidth)
            {
                for(int i = 0; i < naturalWidths.Length; i++)
                {
                    rows.Add(new AccessibilityRow
                    {
                        Indices = new[] {i},
                        Widths = new[] {available},
                        Width = available
                    });
                }
                return rows;
            }
            var rowIndices = new List<int>();
            var rowWidths = new List<float>();
            float rowWidth = 0f;
            for(int i = 0; i < naturalWidths.Length; i++)
            {
                float raw = naturalWidths[i];
                if(float.IsNaN(raw) || float.IsInfinity(raw) || raw <= 0f) raw = 80f;
                float width = Math.Min(available, Math.Max(1f, raw));
                float needed = rowIndices.Count == 0 ? width : rowWidth + spacing + width;
                if(rowIndices.Count > 0 && needed > available + 0.001f)
                {
                    rows.Add(new AccessibilityRow { Indices = rowIndices.ToArray(), Widths = rowWidths.ToArray(), Width = rowWidth });
                    rowIndices = new List<int>();
                    rowWidths = new List<float>();
                    rowWidth = 0f;
                    needed = width;
                }
                rowIndices.Add(i);
                rowWidths.Add(width);
                rowWidth = needed;
            }
            if(rowIndices.Count > 0)
                rows.Add(new AccessibilityRow { Indices = rowIndices.ToArray(), Widths = rowWidths.ToArray(), Width = rowWidth });
            return rows;
        }

        public static List<AccessibilityRow> ComputeTabs(float availableWidth, int count, float gap = 6f, float minTabWidth = 56f)
        {
            var rows = new List<AccessibilityRow>();
            if(count <= 0) return rows;
            float available = float.IsNaN(availableWidth) || float.IsInfinity(availableWidth) || availableWidth <= 0f
                ? 320f
                : Math.Max(80f, availableWidth);
            float spacing = float.IsNaN(gap) || float.IsInfinity(gap) ? 6f : Math.Max(0f, gap);
            float minimum = float.IsNaN(minTabWidth) || float.IsInfinity(minTabWidth) ? 56f : Math.Max(1f, minTabWidth);
            float equal = (available - spacing * (count - 1)) / count;
            if(equal + 0.001f >= minimum)
            {
                var indices = new int[count];
                var widths = new float[count];
                for(int i = 0; i < count; i++)
                {
                    indices[i] = i;
                    widths[i] = equal;
                }
                rows.Add(new AccessibilityRow { Indices = indices, Widths = widths, Width = available });
                return rows;
            }
            for(int i = 0; i < count; i++)
                rows.Add(new AccessibilityRow { Indices = new[] {i}, Widths = new[] {available}, Width = available });
            return rows;
        }

        // The active lesson toolbar always reserves the same four slots in the
        // fixed order Hint, Highlight, Back, Next. Placement depends only on
        // available width and text scale, never on lesson state.
        public static List<AccessibilityRow> ComputeLessonToolbar(float availableWidth, int scalePercent, float gap = 6f)
        {
            float available = float.IsNaN(availableWidth) || float.IsInfinity(availableWidth) || availableWidth <= 0f
                ? 320f
                : (float)Math.Max(1.0, availableWidth);
            float spacing = float.IsNaN(gap) || float.IsInfinity(gap) ? 6f : (float)Math.Max(0.0, gap);
            float scale = (float)Math.Max(1.0, scalePercent / 100.0);
            float comfortable = 88f * scale;
            bool oneRow = available + 0.001f >= comfortable * 4f + spacing * 3f;
            var rows = new List<AccessibilityRow>();
            if(oneRow)
            {
                float each = (float)Math.Max(1.0, (available - spacing * 3f) / 4f);
                rows.Add(new AccessibilityRow
                {
                    Indices = new[] {0, 1, 2, 3},
                    Widths = new[] {each, each, each, each},
                    Width = each * 4f + spacing * 3f
                });
                return rows;
            }
            float half = (float)Math.Max(1.0, (available - spacing) / 2f);
            rows.Add(new AccessibilityRow
            {
                Indices = new[] {0, 1},
                Widths = new[] {half, half},
                Width = half * 2f + spacing
            });
            rows.Add(new AccessibilityRow
            {
                Indices = new[] {2, 3},
                Widths = new[] {half, half},
                Width = half * 2f + spacing
            });
            return rows;
        }
    }

    // Immutable-ish snapshot of the conditions behind the four stable lesson
    // controls. Lessons revalidates this snapshot before acting on a click.
    public sealed class LessonControlState
    {
        public bool Valid;
        public string PackId = "";
        public string PackHash = "";
        public string Developer = "";
        public string Storage = "";
        public bool Temporary;
        public int Index = -1;
        public string StepKind = "";
        public long HighlightInstanceId;
        public bool ReviewCheckpoint;
        public bool Passed;
        public bool HintAvailable;
        public bool HintRevealed;
        public bool HighlightAvailable;
        public bool BackAvailable;
        public bool NextAvailable;
        public bool Busy;
        public bool Compiling;
        public bool PlayMode;
        public bool ConfirmationPending;
        public bool CloseConfirmationPending;
        public bool Complete;
        public bool PrerequisiteBlocked;

        public bool Ready => Valid && !Busy && !Compiling && !PlayMode && !ConfirmationPending && !CloseConfirmationPending;
        public bool CanOperate => Ready && !Complete && !PrerequisiteBlocked;
        public bool HintEnabled => CanOperate && HintAvailable && !HintRevealed;
        public bool HighlightEnabled => CanOperate && HighlightAvailable;
        public bool BackEnabled => CanOperate && BackAvailable && Index > 0;
        public bool NextEnabled => CanOperate && (ReviewCheckpoint ? true : Passed && NextAvailable);
    }

    public enum FocusMove
    {
        Next,
        Previous,
        First,
        Last
    }

    public struct FocusItem
    {
        public string Id;
        public string Label;
        public bool Enabled;
    }

    public sealed class KeyboardFocusModel
    {
        private readonly List<FocusItem> items = new List<FocusItem>();
        public IReadOnlyList<FocusItem> Items => items;
        public string FocusedId { get; private set; }
        public string FocusedLabel
        {
            get
            {
                int index = IndexOf(FocusedId);
                return index >= 0 ? items[index].Label : null;
            }
        }

        public void SetItems(IEnumerable<FocusItem> next)
        {
            var previous = FocusedId;
            int previousIndex = IndexOf(previous);
            items.Clear();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if(next != null)
            {
                foreach(var item in next)
                {
                    if(string.IsNullOrEmpty(item.Id) || !seen.Add(item.Id)) continue;
                    items.Add(item);
                }
            }
            if(previousIndex >= 0 && previousIndex < items.Count && items[previousIndex].Enabled &&
               string.Equals(items[previousIndex].Id, previous, StringComparison.Ordinal))
            {
                FocusedId = previous;
                return;
            }
            if(!string.IsNullOrEmpty(previous))
            {
                int oldPosition = Math.Min(Math.Max(0, previousIndex), Math.Max(0, items.Count - 1));
                for(int offset = 0; offset < items.Count; offset++)
                {
                    int index = (oldPosition + offset) % items.Count;
                    if(items[index].Enabled) { FocusedId = items[index].Id; return; }
                }
            }
            FocusedId = items.FirstOrDefault(x => x.Enabled).Id;
        }

        public bool Focus(string id)
        {
            int index = IndexOf(id);
            if(index < 0 || !items[index].Enabled) return false;
            FocusedId = id;
            return true;
        }

        public string Move(FocusMove move)
        {
            if(items.Count == 0) { FocusedId = null; return null; }
            var enabled = new List<int>();
            for(int i = 0; i < items.Count; i++) if(items[i].Enabled) enabled.Add(i);
            if(enabled.Count == 0) { FocusedId = null; return null; }
            int currentEnabled = -1;
            int currentIndex = IndexOf(FocusedId);
            if(currentIndex >= 0) currentEnabled = enabled.IndexOf(currentIndex);
            int nextPosition;
            switch(move)
            {
                case FocusMove.Previous:
                    nextPosition = currentEnabled < 0 ? enabled.Count - 1 : (currentEnabled - 1 + enabled.Count) % enabled.Count;
                    break;
                case FocusMove.First:
                    nextPosition = 0;
                    break;
                case FocusMove.Last:
                    nextPosition = enabled.Count - 1;
                    break;
                default:
                    nextPosition = currentEnabled < 0 ? 0 : (currentEnabled + 1) % enabled.Count;
                    break;
            }
            FocusedId = items[enabled[nextPosition]].Id;
            return FocusedId;
        }

        public bool Activate(out string id)
        {
            int index = IndexOf(FocusedId);
            if(index >= 0 && items[index].Enabled)
            {
                id = items[index].Id;
                return true;
            }
            id = null;
            return false;
        }

        private int IndexOf(string id)
        {
            if(string.IsNullOrEmpty(id)) return -1;
            for(int i = 0; i < items.Count; i++)
                if(string.Equals(items[i].Id, id, StringComparison.Ordinal)) return i;
            return -1;
        }
    }
}
