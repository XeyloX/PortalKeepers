using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    // Stage C teaching workflow helpers. Operations are bounded and keep
    // diagnostic evaluation separate from learner progress and deferred issues.
    public static class TutorTeaching
    {
        public const string Schema = "tutor-teaching-1";
        public const int MaxIssues = 100, MaxSummary = 240, MaxSteps = 100;
        private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static readonly string IssueFile = Path.Combine(Root, "UserSettings", "TutorDeferredIssues-v1.json");

        [Serializable] public class PortableIssue
        {
            public int step;
            public string code, detail;
        }
        [Serializable] public class AuthoringAudit
        {
            public string schema = Schema, lesson, title;
            public int stepCount, hintCount, advisoryCount;
            public bool readOnly = true, hintsRedacted = true, portable, implementationGuidancePresent, runtimeVerificationMentioned;
            public PortableIssue[] issues, advisories;
            public string[] items;
        }
        [Serializable] public class DiagnosticStep
        {
            public int index;
            public string kind, status, detail;
            public bool passed;
        }
        [Serializable] public class DiagnosticReport
        {
            public string schema = Schema, lesson, title;
            public bool readOnly = true, progressMutation = false;
            public int stepCount, passedCount, failedCount;
            public DiagnosticStep[] steps;
            public string[] items;
        }
        [Serializable] public class Explanation
        {
            public string label, actual, expected, unit, explanation, explanationBasis, hypothesis, status;
            public float tolerance;
            public bool measured;
        }
        [Serializable] public class Assessment
        {
            public string schema = Schema, lesson, stepKind, status, implementation, knowledge, prerequisite;
            public string setupEvidence, implementationEvidence, runtimeEvidence, knowledgeEvidence, evidenceStatus, evidenceSummary, evidenceBoundary;
            public int index, total;
            public bool complete, partial, blocked, checkPassed, stepsComplete, verified, evidencePending;
            public bool implementationRequired, implementationVerified, runtimeRequired, runtimeVerified, knowledgeRequired, knowledgeAttested;
            public string detail;
            public string[] items, missingEvidence, evidenceItems;
            public TutorLessonEvidence.LessonEvidence evidence;
        }
        [Serializable] public class DeferredIssue
        {
            public string id, category, lesson, summary, status, createdUtc, resolvedUtc, resolution;
            public int stepIndex;
        }
        [Serializable] private class IssueBook
        {
            public List<DeferredIssue> items = new List<DeferredIssue>();
        }
        [Serializable] public class IssueReport
        {
            public string schema = Schema;
            public int open, resolved, total;
            public DeferredIssue[] items;
        }
        [Serializable] public class DeveloperReport
        {
            public string schema = Schema, developer, storage;
            public int progressEntries;
            public bool isolated = true;
            public string[] items;
        }

        public static PortableIssue[] ValidatePortable(Lessons.Pack pack)
        {
            var issues = new List<PortableIssue>();
            if(pack == null)
            {
                issues.Add(new PortableIssue {step = -1, code = "missing-pack", detail = "Lesson pack is missing."});
                return issues.ToArray();
            }
            try { Lessons.Validate(new[] {pack}); }
            catch(Exception e)
            {
                issues.Add(new PortableIssue {step = -1, code = "invalid-pack", detail = e.Message});
            }
            if(!string.IsNullOrEmpty(pack.id) && !Regex.IsMatch(pack.id, "^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$"))
                issues.Add(new PortableIssue {step = -1, code = "id-format", detail = "Lesson id must be a short portable identifier."});
            if(pack.steps == null) return issues.ToArray();
            for(int i = 0; i < pack.steps.Length; i++)
            {
                var s = pack.steps[i];
                if(s == null) continue;
                if(s.target != null && (s.target.IndexOf('\\') >= 0 || s.target.Contains("..") || Path.IsPathRooted(s.target)))
                    issues.Add(new PortableIssue {step = i, code = "unsafe-target", detail = "Targets must be project-relative names or Assets/ paths."});
                if(new[] {"asset", "folder", "scriptAsset"}.Contains(s.kind) &&
                   (string.IsNullOrWhiteSpace(s.target) || !s.target.StartsWith("Assets/", StringComparison.Ordinal)))
                    issues.Add(new PortableIssue {step = i, code = "asset-path", detail = "Asset checks require an Assets/ project path."});
                if(s.kind == "prefabInstance" && !string.IsNullOrEmpty(s.value) && !s.value.StartsWith("Assets/", StringComparison.Ordinal))
                    issues.Add(new PortableIssue {step = i, code = "prefab-path", detail = "Prefab source must be an Assets/ path."});
                if(s.kind == "sceneOpen" && (string.IsNullOrWhiteSpace(s.target) || !s.target.StartsWith("Assets/", StringComparison.Ordinal) ||
                   !s.target.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)))
                    issues.Add(new PortableIssue {step = i, code = "scene-path", detail = "Scene checks require an Assets/ .unity path."});
                if(!string.IsNullOrEmpty(s.property) && (s.property.Length > 128 || s.property.Any(char.IsControl)))
                    issues.Add(new PortableIssue {step = i, code = "property-format", detail = "Property paths must be short serialized property paths."});
                if(!string.IsNullOrEmpty(s.hint) && s.hint.Length > 500)
                    issues.Add(new PortableIssue {step = i, code = "hint-length", detail = "Hints are limited to 500 characters."});
                if(s.kind == "reviewCheckpoint" && string.IsNullOrWhiteSpace(s.text))
                    issues.Add(new PortableIssue {step = i, code = "review-text", detail = "Review checkpoints require an explanation prompt."});
            }
            return issues.ToArray();
        }

        private static PortableIssue[] AuthoringAdvisories(Lessons.Pack pack, out bool implementationGuidance, out bool runtimeMentioned)
        {
            implementationGuidance = true;
            runtimeMentioned = true;
            var advisories = new List<PortableIssue>();
            if(pack?.steps == null) return advisories.ToArray();
            var authored = new List<string>();
            for(int i = 0; i < pack.steps.Length; i++)
            {
                var s = pack.steps[i];
                if(s == null) continue;
                authored.Add((s.text ?? "").ToLowerInvariant());
            }
            string combined = string.Join(" \n ", authored.ToArray());
            int firstScript = -1, firstScriptStep = -1;
            bool hasScript = false, hasScriptStep = false, hasReview = false;
            for(int i = 0; i < pack.steps.Length; i++)
            {
                var s = pack.steps[i];
                if(s == null) continue;
                if(s.kind == "script" || s.kind == "scriptAsset") { hasScript = true; if(firstScript < 0) firstScript = i; }
                if(s.kind == "script") { hasScriptStep = true; if(firstScriptStep < 0) firstScriptStep = i; }
                if(s.kind == "reviewCheckpoint") hasReview = true;
            }
            string[] implementationWords = {
                "update", "start method", "start()", "implement", "write code", "read the", "read input", "move vector",
                "movement vector", "gravity", "charactercontroller.move", "controller.move", "velocity", "calculate",
                "method", "logic", "function", "call ", "assign", "input action", "move action", "add code"
            };
            string[] runtimeWords = {"play mode", "playmode", "play-mode", "runtime"};
            implementationGuidance = !hasScript || implementationWords.Any(w => combined.Contains(w));
            runtimeMentioned = !hasScriptStep || runtimeWords.Any(w => combined.Contains(w));
            if(hasScript && !implementationGuidance)
                advisories.Add(new PortableIssue {step = firstScript, code = "implementation-guidance-missing",
                    detail = "Script steps only ask to create or attach a script. Teach a concrete implementation step: empty Start/Update methods compile but do nothing. Empty lifecycle methods compile but compile-time script existence is not verified behavior."});
            if(hasScriptStep && !runtimeMentioned)
                advisories.Add(new PortableIssue {step = firstScriptStep, code = "runtime-verification-missing",
                    detail = "Gameplay/script lesson does not mention a Play Mode or runtime verification step. Review confirmation is an attestation: review confirmation is not gameplay proof."});
            if(hasScript && !hasReview)
                advisories.Add(new PortableIssue {step = firstScript, code = "explanation-checkpoint-missing",
                    detail = "Script lesson has no learner explanation/review checkpoint; add an explicit explanation without treating it as runtime proof."});
            if(hasReview && !hasScript && !hasScriptStep && !runtimeMentioned)
            {
                // Manual/non-gameplay lessons need no runtime step; no advisory.
            }
            return advisories.ToArray();
        }

        public static AuthoringAudit Audit(Lessons.Pack pack)
        {
            var issues = ValidatePortable(pack);
            var steps = pack?.steps ?? Array.Empty<Lessons.Step>();
            int hints = steps.Count(s => s != null && !string.IsNullOrWhiteSpace(s.hint));
            bool implementationGuidance, runtimeMentioned;
            var advisories = AuthoringAdvisories(pack, out implementationGuidance, out runtimeMentioned);
            var items = new List<string> {
                "lesson=" + (pack?.id ?? "none"),
                "stepCount=" + steps.Length,
                "portable=" + (issues.Length == 0 ? "true" : "false"),
                "hintCount=" + hints,
                "advisoryCount=" + advisories.Length,
                "implementationGuidancePresent=" + (implementationGuidance ? "true" : "false"),
                "runtimeVerificationMentioned=" + (runtimeMentioned ? "true" : "false"),
                "hintsRedacted=true",
                "progressMutation=false",
                "authoringAdvisory=true;blocking=false"
            };
            foreach(var issue in issues.Take(32)) items.Add("issue[" + issue.step + "]=" + issue.code + ": " + issue.detail);
            foreach(var advisory in advisories.Take(32)) items.Add("advisory[" + advisory.step + "]=" + advisory.code + ": " + advisory.detail);
            return new AuthoringAudit {
                lesson = pack?.id ?? "none", title = pack?.title ?? "", stepCount = steps.Length, hintCount = hints,
                advisoryCount = advisories.Length, portable = issues.Length == 0, issues = issues, advisories = advisories,
                implementationGuidancePresent = implementationGuidance, runtimeVerificationMentioned = runtimeMentioned,
                items = items.ToArray()
            };
        }

        public static DiagnosticReport Diagnose(Lessons.Pack pack)
        {
            if(pack == null) throw new ArgumentException("Lesson pack is required.");
            Lessons.Validate(new[] {pack});
            var results = new List<DiagnosticStep>();
            var items = new List<string>();
            int passed = 0;
            for(int i = 0; i < pack.steps.Length; i++)
            {
                var s = pack.steps[i];
                Lessons.Check check;
                try { check = Lessons.Evaluate(s); }
                catch(Exception e) { check = new Lessons.Check {passed = false, detail = e.Message}; }
                if(check.passed) passed++;
                results.Add(new DiagnosticStep {index = i, kind = s.kind, passed = check.passed,
                    status = check.passed ? "passed" : "needs-work", detail = check.detail});
                items.Add("step[" + i + "]=kind=" + s.kind + ";status=" + (check.passed ? "passed" : "needs-work") + ";detail=" + check.detail);
            }
            items.Insert(0, "lesson=" + pack.id);
            items.Insert(1, "progressMutation=false");
            items.Insert(2, "hintValuesExposed=false");
            return new DiagnosticReport {
                lesson = pack.id, title = pack.title, stepCount = pack.steps.Length, passedCount = passed,
                failedCount = pack.steps.Length - passed, steps = results.ToArray(), items = items.ToArray()
            };
        }

        public static Explanation ExplainRuntime(RuntimeChecks.Check check)
        {
            if(check == null) throw new ArgumentNullException(nameof(check));
            string declared = (check.explanationBasis ?? "").Trim();
            bool measured = string.Equals(declared, "measured", StringComparison.OrdinalIgnoreCase) ||
                (declared.Length == 0 && (!string.IsNullOrWhiteSpace(check.actual) || !string.IsNullOrWhiteSpace(check.unit) || check.tolerance > 0f));
            string basis = measured ? "measured" : (declared.Length == 0 ? "observed" : declared);
            string hypothesis = check.passed ? "" : (check.likelyCause ?? check.explanation ?? "");
            string explanation = check.passed
                ? "Measured actual value matches the expected value within tolerance."
                : (check.explanation ?? check.detail ?? "The observed value did not meet the expected value.");
            return new Explanation {
                label = check.label, actual = check.actual ?? "", expected = check.expected ?? "", unit = check.unit ?? "",
                tolerance = check.tolerance, measured = measured, explanationBasis = basis,
                explanation = explanation, hypothesis = hypothesis, status = check.passed ? "verified" : "needs-work"
            };
        }

        public static Assessment Assess(string id, int index)
        {
            var pack = Lessons.FindPack(id);
            if(index < 0 || index >= pack.steps.Length) throw new ArgumentException("Invalid step");
            var progress = Lessons.ProgressFor(pack);
            int total = pack.steps.Length;
            bool blocked = Lessons.PrerequisitePending(pack);
            bool stepsComplete = progress.index >= total;
            var step = pack.steps[Mathf.Clamp(index, 0, total - 1)];
            bool current = progress.index == index;
            var check = Lessons.EvaluateWithPrerequisites(pack, index);
            var evidence = TutorLessonEvidence.Assess(pack, progress);
            bool complete = stepsComplete && evidence.verified;
            bool partial = progress.index > 0 && !stepsComplete;
            string implementation;
            if(step.kind == "reviewCheckpoint" && !stepsComplete) implementation = "external-review";
            else if(stepsComplete) implementation = (!evidence.implementationRequired || evidence.implementationVerified) ? "verified" : "needs-work";
            else if(current && check.passed) implementation = (!evidence.implementationRequired || evidence.implementationVerified) ? "verified" : "needs-work";
            else if(current) implementation = "needs-work";
            else implementation = "not-checked";
            int reviewTotal = pack.steps.Count(s => s.kind == "reviewCheckpoint");
            int reviewBefore = pack.steps.Take(Mathf.Clamp(progress.index, 0, total)).Count(s => s.kind == "reviewCheckpoint");
            string knowledge = blocked ? "blocked" : stepsComplete ? (reviewTotal == 0 ? "not-assessed" : "review-confirmed") :
                step.kind == "reviewCheckpoint" && current ? "awaiting-review" : reviewBefore > 0 ? "partial" : "not-assessed";
            string status = blocked ? "prerequisite-blocked" : stepsComplete ? (complete ? "complete" : "evidence-pending") :
                progress.index == 0 ? (check.passed ? "ready-to-advance" : "not-started") :
                partial ? "partial" : "in-progress";
            string detail = stepsComplete ? evidence.summary : check.detail;
            var items = new List<string> {
                "lesson=" + pack.id, "index=" + index, "total=" + total, "status=" + status,
                "implementation=" + implementation, "knowledge=" + knowledge,
                "partial=" + (partial ? "true" : "false"), "blocked=" + (blocked ? "true" : "false"),
                "checkPassed=" + (check.passed ? "true" : "false"), "detail=" + detail,
                "stepsComplete=" + (stepsComplete ? "true" : "false"), "verified=" + (complete ? "true" : "false"),
                "evidencePending=" + (evidence.pending ? "true" : "false"),
                "evidence.setup=" + evidence.setupEvidence + ";implementation=" + evidence.implementationEvidence +
                    ";runtime=" + evidence.runtimeEvidence + ";knowledge=" + evidence.knowledgeEvidence,
                "evidence.missing=" + (evidence.missing.Length == 0 ? "none" : string.Join(",", evidence.missing)),
                "evidence.status=" + evidence.evidenceStatus + ";boundary=" + evidence.boundary,
                "progressMutation=false"
            };
            return new Assessment {
                lesson = pack.id, index = index, total = total, stepKind = step.kind, status = status,
                implementation = implementation, knowledge = knowledge,
                prerequisite = string.IsNullOrEmpty(pack.requires) ? "none" : pack.requires,
                setupEvidence = evidence.setupEvidence, implementationEvidence = evidence.implementationEvidence,
                runtimeEvidence = evidence.runtimeEvidence, knowledgeEvidence = evidence.knowledgeEvidence,
                evidenceStatus = evidence.evidenceStatus, evidenceSummary = evidence.summary, evidenceBoundary = evidence.boundary,
                complete = complete, partial = partial, blocked = blocked, checkPassed = check.passed,
                stepsComplete = stepsComplete, verified = complete, evidencePending = evidence.pending,
                implementationRequired = evidence.implementationRequired, implementationVerified = evidence.implementationVerified,
                runtimeRequired = evidence.runtimeRequired, runtimeVerified = evidence.runtimeVerified,
                knowledgeRequired = evidence.knowledgeRequired, knowledgeAttested = evidence.knowledgeAttested,
                detail = detail, items = items.ToArray(), missingEvidence = evidence.missing ?? Array.Empty<string>(),
                evidenceItems = evidence.items ?? Array.Empty<string>(), evidence = evidence
            };
        }

        public static string IssueStorePath => IssueFile;

        private static IssueBook LoadIssues()
        {
            var book = ProgressStore.Load<IssueBook>(IssueFile, ValidIssues, false);
            if(book.items == null) book.items = new List<DeferredIssue>();
            return book;
        }
        private static bool ValidIssues(IssueBook book) => book != null && book.items != null &&
            book.items.Count <= MaxIssues && book.items.All(i => i != null && !string.IsNullOrWhiteSpace(i.id) &&
                new[] {"gameplay", "tutor", "lesson", "content"}.Contains(i.category) &&
                !string.IsNullOrWhiteSpace(i.summary) && i.summary.Length <= MaxSummary &&
                (i.status == "deferred" || i.status == "resolved"));
        private static void SaveIssues(IssueBook book)
        {
            if(book.items.Count > MaxIssues)
                book.items = book.items.OrderBy(i => i.status == "resolved" ? 1 : 0).ThenByDescending(i => i.createdUtc)
                    .Take(MaxIssues).OrderBy(i => i.createdUtc).ToList();
            ProgressStore.Save(IssueFile, book, ValidIssues);
        }
        public static DeferredIssue AddDeferredIssue(string category, string summary, string lesson, int stepIndex)
        {
            category = (category ?? "").Trim().ToLowerInvariant();
            if(!new[] {"gameplay", "tutor", "lesson", "content"}.Contains(category))
                throw new ArgumentException("Issue category must be gameplay, tutor, lesson or content.");
            summary = (summary ?? "").Trim();
            if(summary.Length == 0 || summary.Length > MaxSummary) throw new ArgumentException("Issue summary must be 1-240 characters.");
            var book = LoadIssues();
            var issue = new DeferredIssue {
                id = Guid.NewGuid().ToString("N"), category = category, summary = summary,
                lesson = string.IsNullOrWhiteSpace(lesson) ? "general" : lesson.Trim(), stepIndex = Mathf.Max(0, stepIndex),
                status = "deferred", createdUtc = DateTime.UtcNow.ToString("O")
            };
            book.items.Add(issue);
            SaveIssues(book);
            return issue;
        }
        public static DeferredIssue ResolveDeferredIssue(string id, string resolution)
        {
            if(string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Issue id is required.");
            resolution = (resolution ?? "").Trim();
            if(resolution.Length == 0 || resolution.Length > MaxSummary) throw new ArgumentException("Resolution must be 1-240 characters.");
            var book = LoadIssues();
            var issue = book.items.FirstOrDefault(i => i.id == id) ?? throw new ArgumentException("Unknown deferred issue.");
            issue.status = "resolved";
            issue.resolution = resolution;
            issue.resolvedUtc = DateTime.UtcNow.ToString("O");
            SaveIssues(book);
            return issue;
        }
        public static IssueReport Issues()
        {
            var book = LoadIssues();
            int open = book.items.Count(i => i.status == "deferred");
            var items = new List<string> {"open=" + open, "resolved=" + (book.items.Count - open), "total=" + book.items.Count};
            foreach(var issue in book.items.OrderByDescending(i => i.createdUtc).Take(32))
                items.Add(issue.status + "[" + issue.id + "]=category=" + issue.category + ";lesson=" + issue.lesson + ";step=" + issue.stepIndex + ";summary=" + issue.summary);
            return new IssueReport {open = open, resolved = book.items.Count - open, total = book.items.Count,
                items = book.items.OrderByDescending(i => i.createdUtc).ToArray()};
        }

        public static DeveloperReport Developer()
        {
            string storage = Lessons.ActiveDeveloperStorage;
            int entries = 0;
            try { entries = Lessons.ProgressEntryCount(); } catch { }
            return new DeveloperReport {
                developer = Lessons.ActiveDeveloper, storage = Path.GetFileName(storage), progressEntries = entries,
                items = new[] {"developer=" + Lessons.ActiveDeveloper, "isolated=true", "storage=" + Path.GetFileName(storage), "progressEntries=" + entries}
            };
        }
    }
}
