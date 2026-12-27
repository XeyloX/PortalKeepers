using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Integrated read-only learning view for the primary Tutor Study window.
    // It composes objective, validation status, expected/actual values,
    // assessment boundaries, safe highlight availability, review and connection
    // indicators without exposing hidden hints, trust keys or mutating progress.
    public static class TutorLearningPanel
    {
        public const string Schema = "tutor-learning-view-1";
        private const string CompactPref = "TutorStudy.UI.Compact";
        private const string LargeTextPref = "TutorStudy.UI.LargeText";
        private const string TextScalePref = "TutorStudy.UI.TextScale";
        private const string HighContrastPref = "TutorStudy.UI.HighContrast";
        private const string RightToLeftPref = "TutorStudy.UI.RightToLeft";
        private const string RightToLeftOverridePref = "TutorStudy.UI.RightToLeftOverride";
        public const int DirectionAuto = -1, DirectionLeftToRight = 0, DirectionRightToLeft = 1;

        [Serializable] public class View
        {
            public string schema = Schema, version, generatedUtc, objective, kind, target, status, expected, actual;
            public string assessment, implementation, knowledge, prerequisite, classification, boundary;
            public string highlightTarget, highlightKind;
            public string highlightStatus, highlightProvider, highlightAction, highlightMessage;
            public string progressMode, progressState, progressMessage;
            public string title, instruction, progressLabel, feedback, language;
            public string taskTitle, taskWhy, objectiveId, validationIntent;
            public string setupEvidence, implementationEvidence, runtimeEvidence, knowledgeEvidence, evidenceStatus, evidenceSummary, evidenceBoundary;
            public string[] missingEvidence = Array.Empty<string>();
            public string[] taskHowTo = Array.Empty<string>();
            public string[] reviewSummary, connectionSummary, items, limitations;
            public bool readOnly = true, progressMutation = false, complete, partial, blocked, checkPassed;
            public bool stepsComplete, evidencePending, implementationRequired, implementationVerified, runtimeRequired, runtimeVerified, knowledgeAttested;
            public bool hintAvailable, hintRevealed, hintTextIncluded = false, rawHintDisclosed = false;
            public bool highlightAvailable, highlightAuto, highlightShown, progressAuto, compact, largeText, highContrast, rightToLeft, temporary;
            public int index, total, textScale = 100, progressRemainingMs;
        }

        public static bool CompactMode { get => EditorPrefs.GetBool(CompactPref, false); set => EditorPrefs.SetBool(CompactPref, value); }
        public static bool HighContrast { get => EditorPrefs.GetBool(HighContrastPref, false); set => EditorPrefs.SetBool(HighContrastPref, value); }
        public static int RightToLeftOverride
        {
            get
            {
                int stored = EditorPrefs.GetInt(RightToLeftOverridePref, DirectionAuto);
                return stored == DirectionLeftToRight || stored == DirectionRightToLeft ? stored : DirectionAuto;
            }
            set => EditorPrefs.SetInt(RightToLeftOverridePref,
                value == DirectionLeftToRight || value == DirectionRightToLeft ? value : DirectionAuto);
        }
        public static bool RightToLeft
        {
            get => ResolveRightToLeft();
            set => RightToLeftOverride = value ? DirectionRightToLeft : DirectionAuto;
        }
        public static bool ResolveRightToLeft(Lessons.Pack pack = null)
        {
            int mode = RightToLeftOverride;
            if(mode == DirectionLeftToRight) return false;
            if(mode == DirectionRightToLeft) return true;
            if(pack == null)
            {
                try
                {
                    var current = Lessons.Current();
                    string id = Value(current.items, "id=");
                    if(!string.IsNullOrEmpty(id) && id != "none") pack = Lessons.FindPack(id);
                }
                catch { }
            }
            return LanguageFor(pack) == "he";
        }
        public static string LanguageFor(Lessons.Pack pack)
        {
            if(pack == null) return "en";
            if(AccessibilityText.ContainsRtl(pack.title)) return "he";
            if(pack.steps != null)
                foreach(var step in pack.steps)
                    if(step != null && (AccessibilityText.ContainsRtl(step.text) || AccessibilityText.ContainsRtl(step.hint))) return "he";
            return "en";
        }

        // TextScalePercent is the current preference. LargeText remains a
        // backward-compatible alias for older Settings toggles and snapshots.
        public static int TextScalePercent
        {
            get
            {
                int stored = EditorPrefs.GetInt(TextScalePref, 0);
                if(stored > 0) return AccessibilityScale.Normalize(stored);
                return AccessibilityScale.FromLegacyLargeText(EditorPrefs.GetBool(LargeTextPref, false));
            }
            set
            {
                int normalized = AccessibilityScale.Normalize(value);
                EditorPrefs.SetInt(TextScalePref, normalized);
                EditorPrefs.SetBool(LargeTextPref, normalized > 100);
            }
        }

        public static bool LargeText
        {
            get => TextScalePercent > 100;
            set
            {
                int current = TextScalePercent;
                if(value) TextScalePercent = current > 100 ? current : AccessibilityScale.FromLegacyLargeText(true);
                else TextScalePercent = AccessibilityScale.Steps[0];
            }
        }

        public static void ResetUiPreferences()
        {
            EditorPrefs.DeleteKey(CompactPref); EditorPrefs.DeleteKey(LargeTextPref);
            EditorPrefs.DeleteKey(TextScalePref);
            EditorPrefs.DeleteKey(HighContrastPref); EditorPrefs.DeleteKey(RightToLeftPref);
            EditorPrefs.DeleteKey(RightToLeftOverridePref);
        }

        private static void ApplyEvidence(View view, TutorTeaching.Assessment assess)
        {
            if(view == null || assess == null) return;
            view.stepsComplete = assess.stepsComplete; view.evidencePending = assess.evidencePending;
            view.implementationRequired = assess.implementationRequired; view.implementationVerified = assess.implementationVerified;
            view.runtimeRequired = assess.runtimeRequired; view.runtimeVerified = assess.runtimeVerified;
            view.knowledgeAttested = assess.knowledgeAttested;
            view.setupEvidence = assess.setupEvidence ?? ""; view.implementationEvidence = assess.implementationEvidence ?? "";
            view.runtimeEvidence = assess.runtimeEvidence ?? ""; view.knowledgeEvidence = assess.knowledgeEvidence ?? "";
            view.evidenceStatus = assess.evidenceStatus ?? ""; view.evidenceSummary = assess.evidenceSummary ?? "";
            view.evidenceBoundary = assess.evidenceBoundary ?? "";
            view.missingEvidence = assess.missingEvidence ?? Array.Empty<string>();
        }

        public static View Capture()
        {
            var view = new View {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                compact = CompactMode, largeText = LargeText, highContrast = HighContrast, textScale = TextScalePercent,
                rightToLeft = ResolveRightToLeft()
            };
            var items = new List<string>();
            try
            {
                var current = Lessons.Current();
                string id = Value(current.items, "id=") ?? "";
                if(string.IsNullOrEmpty(id) || id == "none")
                {
                    view.status = "no-lesson";
                    view.objective = "No lesson active yet";
                    view.title = "Tutor Study";
                    view.instruction = "";
                    view.progressLabel = "No lesson active";
                    view.feedback = "Start or resume a lesson with your AI tutor, or open the optional lesson library.";
                    view.expected = "";
                    view.actual = view.feedback;
                    view.language = "en";
                    view.complete = false;
                    view.temporary = false;
                    view.rightToLeft = ResolveRightToLeft(null);
                    Append(items, "view.status=no-lesson");
                    Append(items, "view.message=" + view.feedback);
                }
                else
                {
                    string title = Value(current.items, "title=") ?? "";
                    int total = ParseInt(Value(current.items, "total="));
                    int index = ParseInt(Value(current.items, "index="));
                    bool complete = Value(current.items, "complete=") == "true";
                    var pack = Lessons.FindPack(id);
                    var progress = Lessons.ProgressFor(pack);
                    int assessIndex = Mathf.Clamp(progress.index, 0, Mathf.Max(0, pack.steps.Length - 1));
                    bool stepsComplete = progress.index >= pack.steps.Length;
                    var assess = stepsComplete ? TutorTeaching.Assess(id, assessIndex) : null;
                    bool lessonComplete = stepsComplete && assess != null && assess.complete;
                    view.objective = title; view.title = pack.title; view.index = Mathf.Clamp(progress.index, 0, total); view.total = total; view.complete = lessonComplete;
                    view.temporary = Lessons.TemporaryActive;
                    view.rightToLeft = ResolveRightToLeft(pack);
                    view.language = LanguageFor(pack);
                    view.progressLabel = lessonComplete ? "Complete" : stepsComplete ? "Steps finished - evidence pending" : "Step " + (view.index + 1) + " of " + total;
                    view.prerequisite = string.IsNullOrEmpty(pack.requires) ? "none" : pack.requires;
                    if(stepsComplete || complete)
                    {
                        if(assess == null) assess = TutorTeaching.Assess(id, assessIndex);
                        view.kind = pack.steps[assessIndex].kind; view.target = pack.steps[assessIndex].target ?? "";
                        view.complete = assess.complete; view.partial = assess.partial; view.blocked = assess.blocked;
                        view.checkPassed = assess.checkPassed; view.assessment = assess.status;
                        view.implementation = assess.implementation; view.knowledge = assess.knowledge;
                        ApplyEvidence(view, assess);
                        view.classification = Classify(assess);
                        view.expected = assess.evidencePending ? "All lesson checks and required evidence verified." : "All lesson checks satisfied.";
                        view.actual = assess.evidencePending ? "Steps finished; evidence pending: " + string.Join(", ", assess.missingEvidence ?? Array.Empty<string>()) + "." : "Lesson complete.";
                        view.feedback = assess.evidencePending ? assess.evidenceSummary : "Lesson complete.";
                        view.instruction = assess.evidencePending
                            ? "Ask your tutor to guide the missing implementation or Play Mode runtime verification. Confirming a review is not gameplay proof."
                            : "";
                        view.boundary = assess.evidenceBoundary;
                        view.hintAvailable = false; view.hintRevealed = false;
                        view.status = assess.evidencePending ? "evidence-pending" : "complete";
                    }
                    else
                    {
                        var step = pack.steps[Mathf.Clamp(progress.index, 0, pack.steps.Length - 1)];
                        var check = Lessons.Evaluate(step);
                        assess = TutorTeaching.Assess(id, progress.index);
                        view.kind = step.kind; view.target = step.target ?? ""; view.complete = assess.complete; view.partial = assess.partial;
                        view.blocked = assess.blocked; view.checkPassed = check.passed; view.assessment = assess.status;
                        view.implementation = assess.implementation; view.knowledge = assess.knowledge;
                        ApplyEvidence(view, assess);
                        view.expected = Expected(step); view.actual = Actual(step, check);
                        view.instruction = step.kind == "reviewCheckpoint" ? ReviewInstruction(pack, step) : step.text;
                        view.feedback = assess.blocked ? "Complete the prerequisite lesson first." : Feedback(step, check);
                        view.hintAvailable = !string.IsNullOrWhiteSpace(step.hint); view.hintRevealed = progress.hint;
                        view.hintTextIncluded = false; view.rawHintDisclosed = false;
                        view.classification = Classify(assess);
                        var guide = TutorLessonGuide.For(pack, progress.index, step);
                        view.taskTitle = guide.title; view.taskHowTo = guide.howTo ?? Array.Empty<string>();
                        view.taskWhy = guide.why; view.objectiveId = guide.objectiveId;
                        view.validationIntent = guide.validationIntent;
                        view.boundary = assess.blocked ? "Prerequisite incomplete; complete prerequisite evidence before advancing." :
                            step.kind == "reviewCheckpoint" ? "Review checkpoint is a learner attestation, not automated verification." :
                            "Implementation evidence is verified separately from knowledge; explanations may distinguish implementation defects from learning gaps.";
                        view.status = assess.blocked ? "blocked" : check.passed ? (string.IsNullOrEmpty(step.hint) || progress.hint ? "verified" : "verified-hint-available") : "needs-work";
                        ResolveHighlight(step, out bool available, out bool auto, out string kind, out string target);
                        view.highlightAvailable = available; view.highlightAuto = auto; view.highlightKind = kind; view.highlightTarget = target;
                        var highlighted = TutorVisualGuidance.ResultIsCurrent(pack, progress.index, step) ? TutorVisualGuidance.LastLessonResult() : null;
                        if(highlighted != null)
                        {
                            view.highlightStatus = highlighted.status;
                            view.highlightProvider = highlighted.provider;
                            view.highlightAction = highlighted.action;
                            view.highlightMessage = highlighted.message;
                            view.highlightShown = highlighted.shown;
                        }
                        else
                        {
                            view.highlightStatus = available ? "not-evaluated" : "unavailable";
                            view.highlightProvider = "none"; view.highlightAction = "none";
                            view.highlightMessage = available ? "Open the lesson to resolve its Inspector guidance." : "No rendered target is available.";
                        }
                        var flow = TutorLessonFlow.Current();
                        view.progressAuto = flow.automaticEnabled;
                        view.progressMode = flow.automaticEnabled ? "auto" : "manual";
                        view.progressState = step.kind == "reviewCheckpoint" ? "review" : flow.state;
                        view.progressMessage = flow.message ?? "";
                        view.progressRemainingMs = (int)Math.Round(Math.Max(0d, flow.remainingSeconds) * 1000d);
                    }
                    Append(items, "view.objective=" + view.objective);
                    Append(items, "view.temporary=" + view.temporary + ";title=" + view.title + ";language=" + view.language);
                    Append(items, "view.progress=" + view.progressLabel);
                    Append(items, "view.instruction=" + view.instruction);
                    Append(items, "view.feedback=" + view.feedback);
                    Append(items, "view.step=" + view.index + "/" + view.total + ";status=" + view.status + ";kind=" + view.kind);
                    Append(items, "view.expected=" + view.expected);
                    Append(items, "view.actual=" + view.actual);
                    Append(items, "view.assessment=" + view.assessment + ";implementation=" + view.implementation + ";knowledge=" + view.knowledge);
                    Append(items, "view.evidence=" + view.evidenceStatus + ";stepsComplete=" + view.stepsComplete + ";pending=" + view.evidencePending);
                    Append(items, "view.evidence.detail=" + view.implementationEvidence + ";runtime=" + view.runtimeEvidence + ";review=" + view.knowledgeEvidence + ";missing=" + string.Join(",", view.missingEvidence ?? Array.Empty<string>()));
                    Append(items, "view.boundary=" + view.boundary);
                    Append(items, "view.hint.available=" + view.hintAvailable + ";revealed=" + view.hintRevealed + ";textIncluded=false");
                    Append(items, "view.highlight.available=" + view.highlightAvailable + ";auto=" + view.highlightAuto + ";target=" + view.highlightTarget);
                    Append(items, "view.highlight.resolution=" + view.highlightStatus + ";provider=" + view.highlightProvider + ";action=" + view.highlightAction + ";shown=" + view.highlightShown);
                    Append(items, "view.progress.mode=" + view.progressMode + ";state=" + view.progressState + ";remainingMs=" + view.progressRemainingMs);
                    Append(items, "view.task.guide=objective:" + view.objectiveId + ";howTo:" + (view.taskHowTo?.Length ?? 0) + ";why:" + !string.IsNullOrEmpty(view.taskWhy) + ";intent:" + view.validationIntent);
                }
            }
            catch(Exception e)
            {
                view.status = "unavailable"; view.objective = "Tutor Study learning view unavailable";
                view.title = "Tutor Study"; view.progressLabel = "Unavailable";
                view.feedback = "The learning view could not be loaded. Ask your AI tutor to check the lesson files.";
                view.actual = e.GetType().Name + ": " + e.Message;
                view.limitations = new[] {"Learning view could not load a lesson: " + e.Message};
                Append(items, "view.status=unavailable");
            }
            view.reviewSummary = Review.Summary();
            view.connectionSummary = TutorHub.ConnectionSnapshot();
            foreach(var line in view.reviewSummary ?? Array.Empty<string>()) Append(items, "view." + line);
            foreach(var line in view.connectionSummary ?? Array.Empty<string>()) Append(items, "view.connection." + line);
            Append(items, "view.preferences=compact:" + view.compact + ";largeText:" + view.largeText + ";highContrast:" + view.highContrast + ";rightToLeft:" + view.rightToLeft + ";textScale:" + view.textScale);
            view.items = items.Take(48).ToArray();
            view.limitations = (view.limitations ?? Array.Empty<string>()).Concat(new[] {
                "Read-only presentation snapshot; it does not advance lesson progress, reveal hints or change selection.",
                "Highlight guidance outlines rendered Inspector fields when available, otherwise reports component, object or action fallback; a ping is never treated as exact.",
                "Automatic progression advances one verified observable step after a short DONE pulse; review checkpoints remain explicit learner attestations.",
                "Visible how-to guidance comes from lesson step text; hidden hints stay hidden until the learner chooses Hint."
            }).Take(12).ToArray();
            return view;
        }

        public static string[] Describe(Lessons.Step step, Lessons.Check check)
        {
            return new[] {"expected=" + Expected(step), "actual=" + Actual(step, check)};
        }
        public static string ExpectedText(Lessons.Step step) => Expected(step);
        public static string ActualText(Lessons.Step step, Lessons.Check check) => Actual(step, check);
        public static string ReviewInstruction(Lessons.Pack pack, Lessons.Step step)
        {
            string title = pack?.title ?? "";
            if(title.IndexOf("movement", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Explain how your movement works to your AI tutor.";
            return "Explain your work to your AI tutor.";
        }

        public static string NextAction(Lessons.Step step, Lessons.Check check)
        {
            if(check == null) return "Complete this step in Unity.";
            if(step == null) return string.IsNullOrWhiteSpace(check.detail) ? (check.passed ? "Ready to continue." : "Complete this step in Unity.") : check.detail;
            if(step.kind == "reviewCheckpoint") return check.passed ? "Review complete." : "Explain your work to your AI tutor.";
            if(check.passed) return "Ready to continue.";
            string target = string.IsNullOrWhiteSpace(step.target) ? "the object" : step.target.Trim();
            string detail = check.detail ?? "";
            if(detail.StartsWith("Earlier step ", StringComparison.Ordinal)) return detail;
            if(step.kind == "mesh" && detail.Length > 0) return detail;
            string component = !string.IsNullOrWhiteSpace(step.component) ? step.component :
                (step.alternatives != null && step.alternatives.Length > 0 && !string.IsNullOrWhiteSpace(step.alternatives[0]) ? step.alternatives[0] : "component");
            if(detail.StartsWith("More than one match", StringComparison.Ordinal))
                return "Keep one object named " + target + ".";
            if(detail.StartsWith("No matching scene object", StringComparison.Ordinal) || detail.StartsWith("Object not found", StringComparison.Ordinal))
            {
                if(new[]{"exists","selected","active","position","rotation","scale","component","componentAbsent","trigger","enabled","script","mesh","property","tag","layer","parent","prefabInstance"}.Contains(step.kind))
                    return "Add " + target + " to the scene.";
            }
            switch(step.kind)
            {
                case "exists": return "Add " + target + " to the scene.";
                case "selected": return "Select " + target + " in the Hierarchy.";
                case "active": return (step.expected ? "Enable " : "Disable ") + target + ".";
                case "component":
                    return "Add " + Article(component) + " " + ChoiceNames(step) + " to " + target + ".";
                case "componentAbsent": return "Remove " + ChoiceNames(step) + " from " + target + ".";
                case "trigger": return "Turn " + (step.expected ? "on" : "off") + " Is Trigger on " + target + ".";
                case "enabled": return (step.expected ? "Enable " : "Disable ") + component + " on " + target + ".";
                case "position": return "Move " + target + " to " + Fmt(step.position) + ".";
                case "rotation": return "Set the rotation of " + target + " to " + Fmt(step.position) + " degrees.";
                case "scale": return "Set the scale of " + target + " to " + Fmt(step.position) + ".";
                case "tag": return "Set the tag on " + target + " to " + step.value + ".";
                case "layer": return "Set the layer on " + target + " to " + step.value + ".";
                case "parent": return string.IsNullOrWhiteSpace(step.value) ? "Remove the parent of " + target + "." : "Parent " + target + " under " + step.value + ".";
                case "prefabInstance": return "Use the prefab source " + step.value + " for " + target + ".";
                case "script":
                    string scriptName = !string.IsNullOrWhiteSpace(step.component) ? step.component :
                        System.IO.Path.GetFileNameWithoutExtension(step.value ?? "");
                    return "Attach " + (string.IsNullOrWhiteSpace(scriptName) ? "the script" : scriptName) + " to " + target + ".";
                case "mesh": return "Assign " + step.value + " to " + target + ".";
                case "property": return "Set " + step.property + " on " + target + " to " + step.value + ".";
                case "saved": return "Save the active scene.";
                case "package": return "Install " + target + (string.IsNullOrWhiteSpace(step.value) ? "" : " " + step.value) + " in Package Manager.";
                case "inputSystem": return "Enable the Input System in Player settings and restart Unity.";
                case "sceneOpen": return "Open " + target + " in Edit mode.";
                case "asset": return "Create or import " + target + ".";
                case "folder": return "Create the folder " + target + ".";
                case "scriptAsset": return "Create or update the script " + target + ".";
                case "inputAction": return "Set " + step.property + " in " + target + " to " + step.value + ".";
                case "inputBinding": return "Bind " + step.property + " to " + step.value + " in " + target + ".";
                case "inputComposite":
                    return "Set up " + step.property + " " + step.value + " composite in " + target +
                        (step.alternatives == null || step.alternatives.Length == 0 ? "." : " with " + string.Join(", ", step.alternatives) + ".");
            }
            return string.IsNullOrWhiteSpace(detail) ? "Complete this step in Unity." : detail;
        }

        private static string Article(string value)
        {
            if(string.IsNullOrEmpty(value)) return "a";
            char first = char.ToLowerInvariant(value[0]);
            return first == 'a' || first == 'e' || first == 'i' || first == 'o' || first == 'u' ? "an" : "a";
        }

        // Component alternatives are valid solutions, so guidance must name
        // them instead of steering the learner to only one implementation.
        private static string[] ChoiceList(Lessons.Step step)
        {
            var names = new List<string>();
            void Add(string raw)
            {
                if(string.IsNullOrWhiteSpace(raw)) return;
                string value = raw.Trim();
                int dot = value.LastIndexOf('.');
                if(dot >= 0 && dot < value.Length - 1) value = value.Substring(dot + 1);
                int plus = value.LastIndexOf('+');
                if(plus >= 0 && plus < value.Length - 1) value = value.Substring(plus + 1);
                if(!names.Contains(value)) names.Add(value);
            }
            Add(step.component);
            if(step.alternatives != null) foreach(string alternative in step.alternatives) Add(alternative);
            return names.ToArray();
        }

        private static string ChoiceNames(Lessons.Step step)
        {
            string[] names = ChoiceList(step);
            return names.Length == 0 ? "the component" : string.Join(" or ", names);
        }

        public static string Feedback(Lessons.Step step, Lessons.Check check)
        {
            if(check == null) return "No result is available for this step yet.";
            if(step == null) return string.IsNullOrEmpty(check.detail) ? (check.passed ? "Ready to continue." : "Complete this step in Unity.") : check.detail;
            if(step.kind == "reviewCheckpoint")
                return check.passed ? "Review complete." : "After the review, continue.";
            if(check.passed) return "Ready to continue.";
            return NextAction(step, check);
        }
        public static string EvidenceLabel(string value)
        {
            switch(value)
            {
                case "verified": return "Verified";
                case "needs-work": return "Needs work";
                case "not-assessed": return "Not assessed yet";
                case "not-checked": return "Not checked yet";
                case "external-review": return "Awaiting tutor review";
                case "awaiting-review": return "Awaiting review";
                case "review-confirmed": return "Review confirmed by learner (attestation only; not gameplay or mastery proof)";
                case "partial": return "Partially complete";
                case "blocked": return "Blocked by prerequisite";
                case "complete": return "Complete";
                case "stub": return "Stub or empty implementation (needs work)";
                case "not-required": return "Not required for this manual/setup lesson";
                case "evidence-pending": return "Steps finished; required evidence pending";
                case "attestation-only": return "Review confirmed by learner only (not gameplay proof)";
                default: return string.IsNullOrWhiteSpace(value) ? "Not available" : value;
            }
        }

        public static void DrawPreferences()
        {
            var session = TutorAccessibilityUI.Active;
            int scale = TextScalePercent;
            var buttons = new List<TutorAccessibilityButton>
            {
                new TutorAccessibilityButton
                {
                    Id = "prefs.compact", Toolbar = true, Label = "Compact: " + (CompactMode ? "On" : "Off"), Selected = CompactMode,
                    OnClick = () => CompactMode = !CompactMode
                },
                new TutorAccessibilityButton
                {
                    Id = "prefs.textScale", Toolbar = true, Label = "Text size: " + scale + "%",
                    OnClick = () => TextScalePercent = AccessibilityScale.Next(TextScalePercent)
                },
                new TutorAccessibilityButton
                {
                    Id = "prefs.highContrast", Toolbar = true, Label = "High contrast: " + (HighContrast ? "On" : "Off"), Selected = HighContrast,
                    OnClick = () => HighContrast = !HighContrast
                },
                new TutorAccessibilityButton
                {
                    Id = "prefs.rtl", Toolbar = true,
                    Label = "Reading direction: " + (RightToLeftOverride == DirectionAuto ? "Auto" : RightToLeftOverride == DirectionRightToLeft ? "Right-to-left" : "Left-to-right"),
                    Selected = RightToLeftOverride != DirectionAuto,
                    OnClick = () => RightToLeftOverride = RightToLeftOverride == DirectionAuto ? DirectionRightToLeft :
                        RightToLeftOverride == DirectionRightToLeft ? DirectionLeftToRight : DirectionAuto
                }
            };
            TutorAccessibilityUI.ButtonRow(session, buttons);
        }

        public static void DrawSummary(View view, bool lessonsView)
        {
            if(view == null) return;
            var session = TutorAccessibilityUI.Active;
            if(!lessonsView)
            {
                TutorAccessibilityUI.Status(session, AccessibleStatus.Create(AccessibilityTone.Info, ReviewSummaryLine(view.reviewSummary)));
                return;
            }
            if(view.status == "no-lesson")
            {
                TutorAccessibilityUI.Status(session, AccessibleStatus.Create(AccessibilityTone.Info, view.feedback));
                return;
            }
            if(view.status == "complete")
            {
                TutorAccessibilityUI.Status(session, AccessibleStatus.Create(AccessibilityTone.Success, "Lesson complete."));
                return;
            }
            if(view.status == "evidence-pending")
            {
                TutorAccessibilityUI.Status(session, AccessibleStatus.Create(AccessibilityTone.Warning, string.IsNullOrWhiteSpace(view.feedback) ? "Steps finished; required evidence pending." : view.feedback));
                return;
            }
            AccessibilityTone tone = view.status == "verified" ? AccessibilityTone.Success :
                view.status == "blocked" || view.status == "unavailable" || view.status == "needs-work" ? AccessibilityTone.Neutral :
                AccessibilityTone.Info;
            TutorAccessibilityUI.Status(session, AccessibleStatus.Create(tone, view.feedback));
        }

        private static string ReviewSummaryLine(string[] summary)
        {
            if(summary == null) return "Review unavailable";
            return string.Join("; ", summary.Take(5));
        }

        private static void ResolveHighlight(Lessons.Step step, out bool available, out bool auto, out string kind, out string target)
        {
            available = false; auto = false; kind = "none"; target = "";
            if(step == null || string.IsNullOrWhiteSpace(step.target)) return;
            if(new[] {"asset", "folder", "scriptAsset", "inputAction", "inputBinding", "inputComposite"}.Contains(step.kind))
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(step.target);
                if(asset != null) { available = true; kind = "asset"; target = step.target; }
            }
            else if(!new[] {"saved", "package", "inputSystem", "sceneOpen", "reviewCheckpoint"}.Contains(step.kind))
            {
                var matches = FindMatches(step.target);
                if(matches.Length == 1) { available = true; kind = "object"; target = step.target; }
            }
            auto = available && TutorHub.TrustedHighlightAllowed && !EditorApplication.isPlayingOrWillChangePlaymode && !string.IsNullOrEmpty(step.target);
        }

        private static string PropertyValue(SerializedProperty property)
        {
            switch(property.propertyType)
            {
                case SerializedPropertyType.Boolean: return property.boolValue ? "true" : "false";
                case SerializedPropertyType.Integer: return property.longValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Float: return property.doubleValue.ToString("F3", CultureInfo.InvariantCulture);
                case SerializedPropertyType.String: return string.IsNullOrEmpty(property.stringValue) ? "(empty)" : property.stringValue;
                case SerializedPropertyType.Vector2: return "(" + Fmt(property.vector2Value.x) + "," + Fmt(property.vector2Value.y) + ")";
                case SerializedPropertyType.Vector3: return Fmt(property.vector3Value);
                case SerializedPropertyType.Enum:
                    return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumNames.Length
                        ? property.enumNames[property.enumValueIndex] : "(unknown)";
                case SerializedPropertyType.ObjectReference:
                    var reference = property.objectReferenceValue;
                    if(reference == null) return "None";
                    string path = AssetDatabase.GetAssetPath(reference);
                    return string.IsNullOrEmpty(path) ? reference.name : path;
                default: return property.propertyType.ToString();
            }
        }

        private static string Expected(Lessons.Step s)
        {
            if(s == null) return "";
            string comp = string.IsNullOrWhiteSpace(s.component) ? "" : " component=" + s.component;
            switch(s.kind)
            {
                case "exists": return "Object exists: " + s.target;
                case "selected": return "Selected object: " + s.target;
                case "active": return s.target + " active=" + s.expected;
                case "position": return s.target + " world position=" + Fmt(s.position) + " tolerance=" + Fmt(s.tolerance) + "m";
                case "rotation": return s.target + " local rotation=" + Fmt(s.position) + " tolerance=" + Fmt(s.tolerance) + "deg";
                case "scale": return s.target + " local scale=" + Fmt(s.position) + " tolerance=" + Fmt(s.tolerance);
                case "component": return s.target + " has " + s.component + (s.alternatives == null || s.alternatives.Length == 0 ? "" : " or " + string.Join("/", s.alternatives));
                case "componentAbsent": return s.target + " lacks " + s.component;
                case "trigger": return s.target + comp + " enabled trigger=" + s.expected;
                case "enabled": return s.target + comp + " enabled=" + s.expected;
                case "tag": return s.target + " tag=" + s.value;
                case "layer": return s.target + " layer=" + s.value;
                case "parent": return s.target + " parent=" + (string.IsNullOrEmpty(s.value) ? "none" : s.value);
                case "property": return s.target + comp + " property " + s.property + "=" + s.value + (s.tolerance > 0 ? " tolerance=" + Fmt(s.tolerance) : "");
                case "script": return s.target + " has script " + s.value;
                case "mesh": return s.target + " Mesh geometry=" + s.value + (s.alternatives == null || s.alternatives.Length == 0 ? "" : " or " + string.Join("/", s.alternatives)) + " with matching collider/controller dimensions";
                case "prefabInstance": return s.target + " is prefab instance of " + s.value;
                case "asset": return "Asset exists: " + s.target;
                case "folder": return "Folder exists: " + s.target;
                case "scriptAsset": return "Compiled MonoBehaviour script: " + s.target + (string.IsNullOrEmpty(s.value) ? "" : " (" + s.value + ")");
                case "inputAction": return "Input action " + s.property + " in " + s.target + " has expected control type " + s.value;
                case "inputBinding": return "Input action " + s.property + " in " + s.target + " includes binding " + s.value;
                case "inputComposite":
                    return "Input action " + s.property + " in " + s.target + " has composite " + s.value +
                        (s.alternatives == null || s.alternatives.Length == 0 ? "" : " with " + string.Join(", ", s.alternatives));
                case "saved": return "Active scene saved (not dirty)";
                case "package": return "Package registered: " + s.target + (string.IsNullOrEmpty(s.value) ? "" : " version " + s.value);
                case "inputSystem": return "Input System enabled and supported";
                case "sceneOpen": return "Active scene is " + s.target + " in Edit mode";
                case "reviewCheckpoint": return "Learner explanation and external review confirmation";
                default: return s.kind + " check for " + (s.target ?? "");
            }
        }

        private static string Actual(Lessons.Step s, Lessons.Check check)
        {
            if(check == null) return "";
            if(s == null) return check.detail ?? "";
            var go = FindMatches(s.target).FirstOrDefault();
            try
            {
                switch(s.kind)
                {
                    case "exists":
                        int count = FindMatches(s.target).Length;
                        return count == 1 ? "Object present in active scene (" + go.name + ")" : count == 0 ? "No matching scene object" : count + " matching scene objects; use a hierarchy path";
                    case "selected": return Selection.activeGameObject != null ? "Selected: " + Selection.activeGameObject.name : "No active selected GameObject";
                    case "active": return go != null ? go.name + " active=" + go.activeInHierarchy : "Object not found";
                    case "position": return go != null ? go.name + " world position=" + Fmt(go.transform.position) : check.detail;
                    case "rotation": return go != null ? go.name + " local Euler=" + Fmt(go.transform.localEulerAngles) : check.detail;
                    case "scale": return go != null ? go.name + " local scale=" + Fmt(go.transform.localScale) : check.detail;
                    case "tag": return go != null ? go.name + " tag=" + go.tag : check.detail;
                    case "layer": return go != null ? go.name + " layer=" + LayerMask.LayerToName(go.layer) : check.detail;
                    case "parent": return go != null ? go.name + " parent=" + (go.transform.parent != null ? go.transform.parent.name : "none") : check.detail;
                    case "mesh":
                        if(go != null)
                        {
                            var identity = TutorPrimitiveIdentity.Assess(go, s.value, s.alternatives, false);
                            return identity.current + (identity.outcome.Length > 0 ? "; outcome=" + identity.outcome : "") +
                                (check.passed ? (identity.alternative ? "; " + identity.detail : "") : (check.detail.Length > 0 && !check.passed ? "; " + check.detail : ""));
                        }
                        break;
                    case "component":
                    case "componentAbsent":
                        if(go != null)
                        {
                            var wanted = new HashSet<string>(ChoiceList(s), StringComparer.Ordinal);
                            var present = go.GetComponents<Component>()
                                .Where(x => x != null && (wanted.Contains(x.GetType().Name) || wanted.Contains(x.GetType().FullName)))
                                .Select(x => x.GetType().Name).Distinct().ToArray();
                            if(s.kind == "componentAbsent")
                                return present.Length == 0 ? "None of " + ChoiceNames(s) + " on " + go.name : "Still attached to " + go.name + ": " + string.Join(", ", present);
                            return present.Length > 0 ? go.name + " has " + string.Join(" or ", present) : "Missing " + ChoiceNames(s) + " on " + go.name;
                        }
                        break;
                    case "property":
                        if(go != null)
                        {
                            var wanted = new HashSet<string>(ChoiceList(s), StringComparer.Ordinal);
                            var components = go.GetComponents<Component>()
                                .Where(x => x != null && (wanted.Contains(x.GetType().Name) || wanted.Contains(x.GetType().FullName))).ToArray();
                            if(components.Length == 1)
                            {
                                using var serialized = new SerializedObject(components[0]);
                                var property = serialized.FindProperty(s.property);
                                if(property == null) return "Missing serialized property " + s.property + " on " + components[0].GetType().Name;
                                return go.name + " " + components[0].GetType().Name + "." + s.property + "=" + PropertyValue(property);
                            }
                            if(components.Length > 1) return "Multiple matching components on " + go.name + "; specify one component type.";
                            return "Missing " + ChoiceNames(s) + " on " + go.name;
                        }
                        break;
                    case "script":
                        if(go != null)
                        {
                            var attached = go.GetComponents<MonoBehaviour>().Where(x => x != null)
                                .Select(x => AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(x)))
                                .Where(x => !string.IsNullOrEmpty(x)).Distinct().ToArray();
                            return attached.Length == 0 ? "No scripts attached to " + go.name : "Attached to " + go.name + ": " + string.Join(", ", attached);
                        }
                        break;
                    case "scriptAsset":
                        var script = AssetDatabase.LoadAssetAtPath<MonoScript>(s.target);
                        var type = script != null ? script.GetClass() : null;
                        return type != null ? "Compiled script: " + type.FullName : string.IsNullOrEmpty(check.detail) ? "Missing or uncompiled script." : check.detail;
                    case "trigger":
                        if(go != null)
                        {
                            var col = go.GetComponents<Collider>().FirstOrDefault();
                            if(col != null) return col.name + " (" + col.GetType().Name + ") enabled=" + col.enabled + " isTrigger=" + col.isTrigger;
                        }
                        break;
                    case "enabled":
                        if(go != null)
                        {
                            var wanted = new HashSet<string>(ChoiceList(s), StringComparer.Ordinal);
                            var c = go.GetComponents<Component>().FirstOrDefault(x => x != null && (wanted.Contains(x.GetType().Name) || wanted.Contains(x.GetType().FullName)));
                            if(c is Behaviour b) return c.GetType().Name + " enabled=" + b.enabled;
                            if(c is Collider collider) return c.GetType().Name + " enabled=" + collider.enabled;
                            if(c is Renderer renderer) return c.GetType().Name + " enabled=" + renderer.enabled;
                        }
                        break;
                    case "inputAction":
                    case "inputBinding":
                    case "inputComposite":
                        return check.passed ? "Input Actions configuration matches." : check.detail;
                    case "saved":
                        var scene = SceneManager.GetActiveScene();
                        return "Scene " + (scene.IsValid() ? scene.name : "invalid") + " dirty=" + (scene.IsValid() && scene.isDirty);
                    case "reviewCheckpoint": return check.passed ? "External review confirmed" : "Awaiting learner explanation and external review";
                }
            }
            catch { }
            string detail = check.detail ?? "";
            if(check.passed)
                return string.IsNullOrEmpty(detail) || detail == "Verified" ? "Verified" :
                    detail.StartsWith("Verified", StringComparison.Ordinal) ? detail : "Verified: " + detail;
            return string.IsNullOrEmpty(detail) ? "Expectation not met" : detail;
        }

        private static string Classify(TutorTeaching.Assessment assess)
        {
            if(assess == null) return "unknown";
            if(assess.blocked) return "prerequisite-gap";
            if(assess.complete) return "complete";
            if(assess.stepsComplete && assess.evidencePending)
                return assess.implementationRequired && !assess.implementationVerified ? "implementation-evidence-required" :
                    assess.runtimeRequired && !assess.runtimeVerified ? "runtime-evidence-required" : "evidence-pending";
            if(assess.stepKind == "reviewCheckpoint") return "knowledge-evidence-required";
            if(assess.implementation == "needs-work") return "implementation-practice-needed";
            return assess.checkPassed ? "implementation-verified" : "implementation-practice-needed";
        }

        private static GameObject[] FindMatches(string name)
        {
            var scene = SceneManager.GetActiveScene();
            if(!scene.IsValid() || !scene.isLoaded || string.IsNullOrWhiteSpace(name)) return Array.Empty<GameObject>();
            var list = new List<GameObject>();
            foreach(var root in scene.GetRootGameObjects())
            {
                if(list.Count >= 500) break;
                foreach(var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if(list.Count >= 500) break;
                    if(string.Equals(t.name, name, StringComparison.Ordinal) ||
                       (name.Contains("/") && AnimationUtility.CalculateTransformPath(t, null) == name)) list.Add(t.gameObject);
                }
            }
            return list.ToArray();
        }

        private static string Value(string[] items, string prefix)
        {
            if(items == null) return null;
            foreach(var item in items)
                if(item != null && item.StartsWith(prefix, StringComparison.Ordinal)) return item.Substring(prefix.Length);
            return null;
        }
        private static int ParseInt(string value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
        private static string Fmt(Vector3 v) => "(" + Fmt(v.x) + "," + Fmt(v.y) + "," + Fmt(v.z) + ")";
        private static string Fmt(float v) => v.ToString("F2", CultureInfo.InvariantCulture);
        private static void Append(List<string> items, string line) { if(items.Count < 64) items.Add(line); }
    }
}
