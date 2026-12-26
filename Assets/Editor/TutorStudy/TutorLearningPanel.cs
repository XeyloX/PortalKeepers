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
        private const string HighContrastPref = "TutorStudy.UI.HighContrast";
        private const string RightToLeftPref = "TutorStudy.UI.RightToLeft";

        [Serializable] public class View
        {
            public string schema = Schema, version, generatedUtc, objective, kind, target, status, expected, actual;
            public string assessment, implementation, knowledge, prerequisite, classification, boundary;
            public string highlightTarget, highlightKind;
            public string[] reviewSummary, connectionSummary, items, limitations;
            public bool readOnly = true, progressMutation = false, complete, partial, blocked, checkPassed;
            public bool hintAvailable, hintRevealed, hintTextIncluded = false, rawHintDisclosed = false;
            public bool highlightAvailable, highlightAuto, compact, largeText, highContrast, rightToLeft;
            public int index, total;
        }

        public static bool CompactMode { get => EditorPrefs.GetBool(CompactPref, false); set => EditorPrefs.SetBool(CompactPref, value); }
        public static bool LargeText { get => EditorPrefs.GetBool(LargeTextPref, false); set => EditorPrefs.SetBool(LargeTextPref, value); }
        public static bool HighContrast { get => EditorPrefs.GetBool(HighContrastPref, false); set => EditorPrefs.SetBool(HighContrastPref, value); }
        public static bool RightToLeft { get => EditorPrefs.GetBool(RightToLeftPref, false); set => EditorPrefs.SetBool(RightToLeftPref, value); }

        public static void ResetUiPreferences()
        {
            EditorPrefs.DeleteKey(CompactPref); EditorPrefs.DeleteKey(LargeTextPref);
            EditorPrefs.DeleteKey(HighContrastPref); EditorPrefs.DeleteKey(RightToLeftPref);
        }

        public static View Capture()
        {
            var view = new View {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                compact = CompactMode, largeText = LargeText, highContrast = HighContrast, rightToLeft = RightToLeft
            };
            var items = new List<string>();
            try
            {
                var current = Lessons.Current();
                string id = Value(current.items, "id=") ?? "";
                string title = Value(current.items, "title=") ?? "";
                int total = ParseInt(Value(current.items, "total="));
                int index = ParseInt(Value(current.items, "index="));
                bool complete = Value(current.items, "complete=") == "true";
                var pack = Lessons.FindPack(id);
                var progress = Lessons.ProgressFor(pack);
                view.objective = title; view.index = Mathf.Clamp(progress.index, 0, total); view.total = total; view.complete = complete;
                view.prerequisite = string.IsNullOrEmpty(pack.requires) ? "none" : pack.requires;
                if(complete || progress.index >= pack.steps.Length)
                {
                    view.status = "complete"; view.expected = "All lesson checks satisfied."; view.actual = "Lesson complete.";
                    view.assessment = "complete"; view.boundary = "Complete implementation steps do not by themselves prove durable knowledge; review checkpoints and explanations remain learner-confirmed.";
                    view.hintAvailable = false; view.hintRevealed = false;
                }
                else
                {
                    var step = pack.steps[Mathf.Clamp(progress.index, 0, pack.steps.Length - 1)];
                    var check = Lessons.Evaluate(step);
                    var assess = TutorTeaching.Assess(id, progress.index);
                    view.kind = step.kind; view.target = step.target ?? ""; view.complete = assess.complete; view.partial = assess.partial;
                    view.blocked = assess.blocked; view.checkPassed = check.passed; view.assessment = assess.status;
                    view.implementation = assess.implementation; view.knowledge = assess.knowledge;
                    view.expected = Expected(step); view.actual = Actual(step, check);
                    view.hintAvailable = !string.IsNullOrWhiteSpace(step.hint); view.hintRevealed = progress.hint;
                    view.hintTextIncluded = false; view.rawHintDisclosed = false;
                    view.classification = Classify(assess);
                    view.boundary = assess.blocked ? "Prerequisite incomplete; complete prerequisite evidence before advancing." :
                        step.kind == "reviewCheckpoint" ? "Review checkpoint is a learner attestation, not automated verification." :
                        "Implementation evidence is verified separately from knowledge; explanations may distinguish implementation defects from learning gaps.";
                    view.status = assess.blocked ? "blocked" : check.passed ? (string.IsNullOrEmpty(step.hint) || progress.hint ? "verified" : "verified-hint-available") : "needs-work";
                    ResolveHighlight(step, out bool available, out bool auto, out string kind, out string target);
                    view.highlightAvailable = available; view.highlightAuto = auto; view.highlightKind = kind; view.highlightTarget = target;
                }
                Append(items, "view.objective=" + view.objective);
                Append(items, "view.step=" + view.index + "/" + view.total + ";status=" + view.status + ";kind=" + view.kind);
                Append(items, "view.expected=" + view.expected);
                Append(items, "view.actual=" + view.actual);
                Append(items, "view.assessment=" + view.assessment + ";implementation=" + view.implementation + ";knowledge=" + view.knowledge);
                Append(items, "view.boundary=" + view.boundary);
                Append(items, "view.hint.available=" + view.hintAvailable + ";revealed=" + view.hintRevealed + ";textIncluded=false");
                Append(items, "view.highlight.available=" + view.highlightAvailable + ";auto=" + view.highlightAuto + ";target=" + view.highlightTarget);
            }
            catch(Exception e)
            {
                view.status = "unavailable"; view.objective = "Tutor Study learning view unavailable";
                view.actual = e.GetType().Name + ": " + e.Message;
                view.limitations = new[] {"Learning view could not load a lesson: " + e.Message};
                Append(items, "view.status=unavailable");
            }
            view.reviewSummary = Review.Summary();
            view.connectionSummary = TutorHub.ConnectionSnapshot();
            foreach(var line in view.reviewSummary ?? Array.Empty<string>()) Append(items, "view." + line);
            foreach(var line in view.connectionSummary ?? Array.Empty<string>()) Append(items, "view.connection." + line);
            Append(items, "view.preferences=compact:" + view.compact + ";largeText:" + view.largeText + ";highContrast:" + view.highContrast + ";rightToLeft:" + view.rightToLeft);
            view.items = items.Take(48).ToArray();
            view.limitations = (view.limitations ?? Array.Empty<string>()).Concat(new[] {
                "Read-only presentation snapshot; it does not advance lesson progress, reveal hints or change selection.",
                "Highlight automation is limited to the verified current target when local trust, evidence guidance and auto-highlight preferences allow it in Edit mode."
            }).Take(12).ToArray();
            return view;
        }

        public static string[] Describe(Lessons.Step step, Lessons.Check check)
        {
            return new[] {"expected=" + Expected(step), "actual=" + Actual(step, check)};
        }

        public static void DrawPreferences()
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                bool compact = GUILayout.Toggle(CompactMode, "Compact", EditorStyles.toolbarButton);
                if(compact != CompactMode) CompactMode = compact;
                bool large = GUILayout.Toggle(LargeText, "Large text", EditorStyles.toolbarButton);
                if(large != LargeText) LargeText = large;
                bool contrast = GUILayout.Toggle(HighContrast, "High contrast", EditorStyles.toolbarButton);
                if(contrast != HighContrast) HighContrast = contrast;
                bool rtl = GUILayout.Toggle(RightToLeft, "RTL labels", EditorStyles.toolbarButton);
                if(rtl != RightToLeft) RightToLeft = rtl;
            }
        }

        public static void DrawSummary(View view, bool lessonsView)
        {
            if(view == null) return;
            var style = new GUIStyle(EditorStyles.helpBox) {wordWrap = true};
            if(LargeText) style.fontSize = Mathf.Max(12, EditorStyles.label.fontSize + 3);
            if(RightToLeft) style.alignment = TextAnchor.MiddleRight;
            string summary = lessonsView
                ? view.status + " | " + (string.IsNullOrEmpty(view.objective) ? "No lesson" : view.objective) +
                  (string.IsNullOrEmpty(view.kind) ? "" : " | step " + (view.index + 1) + "/" + view.total + " " + view.kind) +
                  " | implementation=" + (string.IsNullOrEmpty(view.implementation) ? "n/a" : view.implementation) +
                  " | knowledge=" + (string.IsNullOrEmpty(view.knowledge) ? "n/a" : view.knowledge)
                : ReviewSummaryLine(view.reviewSummary);
            if(CompactMode) GUILayout.Label(summary, style);
            else
            {
                EditorGUILayout.HelpBox(summary, MessageType.None);
                if(lessonsView && !string.IsNullOrEmpty(view.expected))
                {
                    GUILayout.Label("Expected: " + view.expected, style);
                    GUILayout.Label("Actual: " + view.actual, style);
                    if(view.highlightAvailable) GUILayout.Label("Highlight target: " + view.highlightTarget + (view.highlightAuto ? " (automatic when trusted)" : " (manual)"), style);
                }
            }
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
                case "mesh": return s.target + " uses mesh " + s.value;
                case "prefabInstance": return s.target + " is prefab instance of " + s.value;
                case "asset": return "Asset exists: " + s.target;
                case "folder": return "Folder exists: " + s.target;
                case "scriptAsset": return "Compiled script asset: " + s.target;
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
                    case "exists": return go != null ? "Object present in active scene (" + go.name + ")" : "No matching scene object";
                    case "selected": return Selection.activeGameObject != null ? "Selected: " + Selection.activeGameObject.name : "No active selected GameObject";
                    case "active": return go != null ? go.name + " active=" + go.activeInHierarchy : "Object not found";
                    case "position": return go != null ? go.name + " world position=" + Fmt(go.transform.position) : check.detail;
                    case "rotation": return go != null ? go.name + " local Euler=" + Fmt(go.transform.localEulerAngles) : check.detail;
                    case "scale": return go != null ? go.name + " local scale=" + Fmt(go.transform.localScale) : check.detail;
                    case "tag": return go != null ? go.name + " tag=" + go.tag : check.detail;
                    case "layer": return go != null ? go.name + " layer=" + LayerMask.LayerToName(go.layer) : check.detail;
                    case "parent": return go != null ? go.name + " parent=" + (go.transform.parent != null ? go.transform.parent.name : "none") : check.detail;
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
                            var c = go.GetComponents<Component>().FirstOrDefault(x => x != null && (x.GetType().Name == s.component || x.GetType().FullName == s.component));
                            if(c is Behaviour b) return c.GetType().Name + " enabled=" + b.enabled;
                        }
                        break;
                    case "saved":
                        var scene = SceneManager.GetActiveScene();
                        return "Scene " + (scene.IsValid() ? scene.name : "invalid") + " dirty=" + (scene.IsValid() && scene.isDirty);
                    case "reviewCheckpoint": return check.passed ? "External review confirmed" : "Awaiting learner explanation and external review";
                }
            }
            catch { }
            return check.passed ? "Verified: " + (check.detail ?? "") : (check.detail ?? "Expectation not met");
        }

        private static string Classify(TutorTeaching.Assessment assess)
        {
            if(assess == null) return "unknown";
            if(assess.blocked) return "prerequisite-gap";
            if(assess.stepKind == "reviewCheckpoint") return "knowledge-evidence-required";
            if(assess.complete) return "complete";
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
