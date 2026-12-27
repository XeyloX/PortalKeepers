using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    // Accessible lesson-pack authoring/import controller. Preview is read-only;
    // apply is reachable only after a fresh preview and, when required, a separate
    // replacement confirmation. Progress and selection are never touched; after a
    // successful apply the controller explicitly reloads lessons so the catalog is
    // current without auto-selecting a lesson.
    public static class TutorLessonPackController
    {
        public const int MaxUiPackageChars = TutorLessonPacks.MaxPackageChars;
        public static string PackageJson { get; private set; } = "";
        public static bool ReplaceExisting { get; private set; }
        public static string TemplateId { get; private set; } = TutorLessonDrafts.CreateCheckpointId;
        public static string LessonId { get; private set; } = "";
        public static string Author { get; private set; } = "";
        public static string PrerequisiteLessonId { get; private set; } = "";
        public static TutorLessonPacks.Preview Preview { get; private set; }
        public static TutorLessonPacks.ApplyResult LastApply { get; private set; }
        public static TutorLessonDrafts.Draft LastDraft { get; private set; }
        public static string StatusMessage { get; private set; } = "";
        public static string ErrorMessage { get; private set; } = "";
        public static string PreviewedJson { get; private set; } = "";
        public static string PreviewedStateFingerprint { get; private set; } = "";
        private static bool previewedReplaceExisting;

        public static void Reset()
        {
            PackageJson = "";
            ReplaceExisting = false;
            TemplateId = TutorLessonDrafts.CreateCheckpointId;
            LessonId = "";
            Author = "";
            PrerequisiteLessonId = "";
            Preview = null;
            LastApply = null;
            LastDraft = null;
            StatusMessage = "";
            ErrorMessage = "";
            PreviewedJson = "";
            PreviewedStateFingerprint = "";
            previewedReplaceExisting = false;
        }

        public static void SetPackageText(string json)
        {
            string next = json ?? "";
            if (string.Equals(PackageJson, next, StringComparison.Ordinal)) return;
            PackageJson = next;
            InvalidatePreview("Package text changed. Preview again before applying.");
        }

        public static void SetReplaceExisting(bool value)
        {
            if (ReplaceExisting == value) return;
            ReplaceExisting = value;
            InvalidatePreview("Replacement option changed. Preview again before applying.");
        }

        public static void SetTemplateId(string id)
        {
            TemplateId = Bounded(id, TutorLessonPacks.MaxId);
        }

        public static void SetLessonId(string id)
        {
            LessonId = Bounded(id, TutorLessonPacks.MaxId);
        }

        public static void SetAuthor(string author)
        {
            Author = Bounded(author, TutorLessonPacks.MaxAuthor);
        }

        public static void SetPrerequisiteLessonId(string id)
        {
            PrerequisiteLessonId = Bounded(id, TutorLessonPacks.MaxId);
        }

        public static void ReportError(Exception exception)
        {
            string message = exception == null ? "Unknown lesson pack error." : (exception.Message ?? "Lesson pack error.");
            try { message = TutorSecurityPrivacy.Redact(message); } catch { }
            if (message.Length > 400) message = message.Substring(0, 400);
            ErrorMessage = message;
        }

        public static void ClearMessages()
        {
            ErrorMessage = "";
            StatusMessage = "";
        }

        public static TutorLessonPacks.Preview PreviewPackage(bool replaceExisting)
        {
            ErrorMessage = "";
            ReplaceExisting = replaceExisting;
            if (string.IsNullOrWhiteSpace(PackageJson) || PackageJson.Length > MaxUiPackageChars)
                throw new ArgumentException("Lesson package JSON must be 1-" + MaxUiPackageChars + " characters.");
            var preview = TutorLessonPacks.Inspect(PackageJson, null, replaceExisting);
            if (!IsStateFingerprint(preview.stateFingerprint) || preview.replaceExisting != replaceExisting)
                throw new InvalidDataException("Preview did not produce a valid replacement-bound state fingerprint.");
            Preview = preview;
            PreviewedJson = PackageJson;
            PreviewedStateFingerprint = preview.stateFingerprint;
            previewedReplaceExisting = replaceExisting;
            LastApply = null;
            StatusMessage = preview.readOnly && !preview.progressMutation
                ? "Previewed package " + preview.packageId + " (" + preview.status + "); no files or progress changed."
                : "Preview completed.";
            return preview;
        }

        public static TutorLessonDrafts.Draft GenerateDraft(
            string templateId, string lessonId, string author, string prerequisiteLessonId)
        {
            ErrorMessage = "";
            var draft = TutorLessonDrafts.CreateDraft(templateId, lessonId, author, null, prerequisiteLessonId);
            string json = TutorLessonPacks.Serialize(draft.package, false);
            if (json.Length > MaxUiPackageChars)
                throw new InvalidDataException("Generated draft exceeds the bounded editor limit.");
            PackageJson = json;
            ReplaceExisting = false;
            TemplateId = draft.template ?? templateId ?? "";
            LastDraft = draft;
            LastApply = null;
            if (draft.preview == null || !IsStateFingerprint(draft.preview.stateFingerprint) || draft.preview.replaceExisting)
                throw new InvalidDataException("Generated draft preview did not produce a valid state fingerprint.");
            Preview = draft.preview;
            PreviewedJson = json;
            PreviewedStateFingerprint = draft.preview.stateFingerprint;
            previewedReplaceExisting = false;
            StatusMessage = "Generated in-memory draft " + draft.template + " (preview status " + draft.preview.status + "); nothing was written or executed.";
            return draft;
        }

        public static TutorLessonPacks.ApplyResult ApplyPreviewed(bool confirmReplacement)
        {
            ErrorMessage = "";
            if (Preview == null || string.IsNullOrEmpty(PreviewedJson) ||
                !string.Equals(PreviewedJson, PackageJson, StringComparison.Ordinal) ||
                previewedReplaceExisting != ReplaceExisting ||
                Preview.replaceExisting != previewedReplaceExisting ||
                !IsStateFingerprint(PreviewedStateFingerprint) ||
                !string.Equals(PreviewedStateFingerprint, Preview.stateFingerprint, StringComparison.Ordinal))
                throw new InvalidOperationException("Preview the current lesson package with its approved state fingerprint before applying.");
            if (!Preview.valid || Preview.status == "invalid")
                throw new InvalidDataException("Lesson package preview is invalid; fix validation issues before applying.");
            if (Preview.status == "blocked")
                throw new InvalidOperationException("Lesson package is blocked by missing dependencies or conflicts.");
            if (Preview.status != "ready" && Preview.status != "up-to-date")
                throw new InvalidOperationException("Lesson package is not ready to apply.");
            bool replace = previewedReplaceExisting;
            if (Preview.requiresReplace && !confirmReplacement)
                throw new InvalidOperationException("Explicit replacement confirmation is required for conflicting local or foreign lesson files.");
            TutorLessonPacks.ApplyResult applied;
            try
            {
                applied = TutorLessonPacks.Apply(PackageJson, true, replace, null, PreviewedStateFingerprint);
            }
            catch (InvalidOperationException e) when (e.Message != null && e.Message.IndexOf("preview-stale", StringComparison.Ordinal) >= 0)
            {
                Preview = null;
                PreviewedJson = "";
                PreviewedStateFingerprint = "";
                previewedReplaceExisting = false;
                LastApply = null;
                StatusMessage = "Preview is stale; nothing was written. Preview again and confirm again before applying; the previous approval was discarded.";
                ReportError(e);
                throw;
            }
            if (applied.reloadRequired) Lessons.Reload();
            LastApply = applied;
            Preview = null;
            PreviewedJson = "";
            PreviewedStateFingerprint = "";
            previewedReplaceExisting = false;
            ReplaceExisting = false;
            StatusMessage = applied.upToDate
                ? "Lesson package is already up to date; no files were written and lessons were not reloaded."
                : "Applied lesson package " + applied.packageId + " version " + applied.packVersion +
                  "; lessons reloaded explicitly and selection/progress were left unchanged.";
            return applied;
        }

        private static void InvalidatePreview(string message)
        {
            Preview = null;
            PreviewedJson = "";
            PreviewedStateFingerprint = "";
            previewedReplaceExisting = false;
            LastApply = null;
            ErrorMessage = "";
            StatusMessage = message;
        }

        private static bool IsStateFingerprint(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        private static string Bounded(string value, int max)
        {
            string text = (value ?? "").Trim();
            return text.Length > max ? text.Substring(0, max) : text;
        }
    }

    public sealed class TutorLessonPackWindow : EditorWindow
    {
        [NonSerialized] private TutorAccessibilitySession accessibility;
        private Vector2 scroll;
        private TutorAccessibilitySession Accessibility => accessibility ??= new TutorAccessibilitySession();

        [MenuItem("Tools/Unity Tutor/Advanced Tools/Lesson Packs")]
        public static void Open()
        {
            var window = GetWindow<TutorLessonPackWindow>("Tutor Lesson Packs");
            window.minSize = new Vector2(360f, 360f);
            window.Show();
            window.Focus();
            window.Repaint();
        }

        private void OnEnable()
        {
            accessibility = new TutorAccessibilitySession();
        }

        private void OnGUI()
        {
            var session = Accessibility;
            TutorAccessibilityUI.Begin(session, position.width);
            try
            {
                if (session.ConsumeCancel()) TutorLessonPackController.ClearMessages();
                scroll = TutorAccessibilityUI.BeginScrollView(scroll);
                TutorAccessibilityUI.Label(session, "Lesson Packs", bold: true);
                TutorAccessibilityUI.Label(session, "Preview is read-only. Apply requires an explicit button click; replacement conflicts require a separate confirmation. Progress and selection are never changed automatically.", mini: true);
                if (!string.IsNullOrEmpty(TutorLessonPackController.StatusMessage))
                    TutorAccessibilityUI.Banner(session, AccessibleStatus.Create(AccessibilityTone.Info, TutorLessonPackController.StatusMessage));
                if (!string.IsNullOrEmpty(TutorLessonPackController.ErrorMessage))
                    TutorAccessibilityUI.Banner(session, AccessibleStatus.Create(AccessibilityTone.Error, TutorLessonPackController.ErrorMessage));

                TutorAccessibilityUI.Label(session, "Package JSON (untrusted lesson data; validated before any write)", bold: true);
                GUI.SetNextControlName("packs.package-json");
                string packageText = EditorGUILayout.TextArea(TutorLessonPackController.PackageJson ?? "", GUILayout.MinHeight(110f));
                if (!string.Equals(packageText, TutorLessonPackController.PackageJson, StringComparison.Ordinal))
                    TutorLessonPackController.SetPackageText(packageText);
                bool replace = EditorGUILayout.Toggle("Allow explicit replacement of conflicting local/foreign lessons", TutorLessonPackController.ReplaceExisting);
                if (replace != TutorLessonPackController.ReplaceExisting)
                    TutorLessonPackController.SetReplaceExisting(replace);
                if (TutorAccessibilityUI.Button(session, "packs.preview", "Preview package (read-only)"))
                {
                    try
                    {
                        TutorLessonPackController.PreviewPackage(TutorLessonPackController.ReplaceExisting);
                    }
                    catch (Exception e)
                    {
                        TutorLessonPackController.ReportError(e);
                    }
                }
                DrawPreview(session);

                TutorAccessibilityUI.Label(session, "Draft templates (in-memory only; no writes or execution)", bold: true);
                foreach (var template in TutorLessonDrafts.Templates())
                {
                    if (TutorAccessibilityUI.Button(session, "packs.template." + template.id,
                        template.title + " - " + template.description,
                        selected: string.Equals(TutorLessonPackController.TemplateId, template.id, StringComparison.Ordinal)))
                        TutorLessonPackController.SetTemplateId(template.id);
                }
                GUI.SetNextControlName("packs.lesson-id");
                string lessonId = EditorGUILayout.TextField("Lesson id (optional)", TutorLessonPackController.LessonId);
                TutorLessonPackController.SetLessonId(lessonId);
                GUI.SetNextControlName("packs.author");
                string author = EditorGUILayout.TextField("Author (optional)", TutorLessonPackController.Author);
                TutorLessonPackController.SetAuthor(author);
                GUI.SetNextControlName("packs.prerequisite");
                string prerequisite = EditorGUILayout.TextField("Prerequisite lesson id (optional)", TutorLessonPackController.PrerequisiteLessonId);
                TutorLessonPackController.SetPrerequisiteLessonId(prerequisite);
                if (TutorAccessibilityUI.Button(session, "packs.draft", "Generate draft and preview"))
                {
                    try
                    {
                        TutorLessonPackController.GenerateDraft(
                            TutorLessonPackController.TemplateId,
                            string.IsNullOrWhiteSpace(TutorLessonPackController.LessonId) ? null : TutorLessonPackController.LessonId,
                            TutorLessonPackController.Author,
                            string.IsNullOrWhiteSpace(TutorLessonPackController.PrerequisiteLessonId) ? null : TutorLessonPackController.PrerequisiteLessonId);
                    }
                    catch (Exception e)
                    {
                        TutorLessonPackController.ReportError(e);
                    }
                }
                DrawDraft(session);
                TutorAccessibilityUI.EndScrollView();
            }
            finally
            {
                TutorAccessibilityUI.End(session);
            }
        }

        private void DrawPreview(TutorAccessibilitySession session)
        {
            var preview = TutorLessonPackController.Preview;
            if (preview == null) return;
            TutorAccessibilityUI.Label(session, "Preview: " + preview.packageId + " - " + preview.status +
                " (valid=" + preview.valid + ", portable=" + preview.portable + ", readOnly=" + preview.readOnly +
                ", progressMutation=" + preview.progressMutation + ", hintsRedacted=" + preview.hintsRedacted + ")", bold: true);
            TutorAccessibilityUI.Label(session, "Package " + preview.packVersion + ", lessons=" + preview.lessonCount +
                ", steps=" + preview.stepCount + ", objectives=" + preview.objectiveCount + ", sha256=" + preview.packageSha256 +
                ", replaceExisting=" + preview.replaceExisting + ", stateFingerprint=" + preview.stateFingerprint);
            if (preview.missingDependencies != null && preview.missingDependencies.Length > 0)
                TutorAccessibilityUI.Label(session, "Missing prerequisites: " + string.Join(", ", preview.missingDependencies));
            foreach (var issue in preview.issues ?? Array.Empty<TutorLessonPacks.Issue>())
                TutorAccessibilityUI.Label(session, "Issue: " + issue.code + " " + issue.lessonId + " step " + issue.step + " - " + issue.detail);
            foreach (var conflict in preview.conflicts ?? Array.Empty<TutorLessonPacks.Conflict>())
                TutorAccessibilityUI.Label(session, "Conflict: " + conflict.code + " " + conflict.lessonId + " - " + conflict.detail);
            foreach (var lesson in preview.lessons ?? Array.Empty<TutorLessonPacks.LessonSummary>())
                TutorAccessibilityUI.Label(session, "Lesson " + lesson.id + ": " + lesson.action + " v" + lesson.version +
                    ", steps=" + lesson.stepCount + ", requiresReplace=" + lesson.requiresReplace + ", sha256=" + lesson.sha256);
            if (preview.status == "up-to-date")
            {
                if (TutorAccessibilityUI.Button(session, "packs.apply", "Confirm apply (already up to date)")) Apply(false);
            }
            else if (preview.status == "ready" && preview.requiresReplace)
            {
                TutorAccessibilityUI.Banner(session, AccessibleStatus.Create(AccessibilityTone.Warning,
                    "This package needs explicit replacement of conflicting local/foreign lesson files. Backups are created first; confirm only if you intend this replacement."));
                if (TutorAccessibilityUI.Button(session, "packs.apply-replace", "Confirm replacement and apply"))
                    Apply(true);
            }
            else if (preview.status == "ready")
            {
                if (TutorAccessibilityUI.Button(session, "packs.apply", "Confirm apply package"))
                    Apply(false);
            }
        }

        private void DrawDraft(TutorAccessibilitySession session)
        {
            var draft = TutorLessonPackController.LastDraft;
            if (draft == null) return;
            TutorAccessibilityUI.Label(session, "Draft: " + draft.schema + " template=" + draft.template +
                " written=" + draft.written + " autoImported=" + draft.autoImported +
                " progressMutation=" + draft.progressMutation + " explicitApprovalRequired=" + draft.explicitApprovalRequired);
            foreach (var item in draft.items ?? Array.Empty<string>()) TutorAccessibilityUI.Label(session, item);
            if (draft.project != null)
                TutorAccessibilityUI.Label(session, "Project facts (relative-only, read-only, bounded): files=" + draft.project.filesScanned +
                    ", scenes=" + draft.project.scenesFound + ", scripts=" + draft.project.scriptsFound +
                    ", prefabs=" + draft.project.prefabsFound + ", packages=" + draft.project.packagesFound +
                    ", truncated=" + draft.project.truncated);
            foreach (var item in draft.limitations ?? Array.Empty<string>()) TutorAccessibilityUI.Label(session, "Limit: " + item);
        }

        private static void Apply(bool confirmReplacement)
        {
            try
            {
                TutorLessonPackController.ApplyPreviewed(confirmReplacement);
            }
            catch (Exception e)
            {
                TutorLessonPackController.ReportError(e);
            }
        }
    }
}
