using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    // Corrective development M04: durable, bounded local attempt history per
    // learner. Candidate evidence only; never infers mastery, mutates lesson
    // progress or stores credentials/paths.
    public static class TutorAttemptLedger
    {
        public const string Schema = "tutor-attempt-history-1";
        public const int MaxTotal = 512, MaxRecent = 64, MaxNote = 160, MaxStep = 100000;
        public static string StorePathOverride;
        public static readonly string[] Kinds = {"practice", "diagnostic", "explanation", "debugging", "review"};
        public static readonly string[] Outcomes = {"passed", "failed", "blocked", "cancelled"};
        private static readonly object Sync = new object();
        private static readonly Regex PortableLessonPattern = new Regex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant);

        [Serializable] public class Attempt
        {
            public string id, learner, lesson, kind, outcome, note, timestampUtc;
            public int stepIndex;
            public bool independent;
        }
        [Serializable] private class Store
        {
            public string schema;
            public List<Attempt> items = new List<Attempt>();
        }
        [Serializable] public class Mistake
        {
            public string lesson, kind;
            public int count;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, learner, revision;
            public bool readOnly = true, bounded = true, progressMutation = false;
            public int total, passed, failed, blocked, cancelled, mistakeCount, totalMistakeCount, returnedMistakeCount, returned;
            public Attempt[] recent;
            public Mistake[] mistakes;
            public string[] items, limitations;
        }
        [Serializable] public class FailureGroup
        {
            public string kind;
            public int stepIndex, failed, blocked, count, independentCount, assistedOrUnmarkedCount;
        }
        [Serializable] public class LessonContinuity
        {
            public string schema = "tutor-attempt-continuity-1", lesson, revision, lastOutcome, lastKind, lastTimestampUtc, resumeMode, guidance;
            public bool hasHistory, lastIndependent, readOnly = true, bounded = true, progressMutation = false;
            public int total, passed, failed, blocked, cancelled, lastStepIndex, mistakeCount, totalMistakeCount;
            public int independentCount, assistedOrUnmarkedCount, independentPassed, assistedOrUnmarkedPassed;
            public int independentFailedOrBlocked, assistedOrUnmarkedFailedOrBlocked, failureGroupCount, totalFailureGroupCount;
            public string[] recent, items, limitations;
            public Mistake[] mistakes;
            public FailureGroup[] failureGroups;
        }

        private static string StorePath => string.IsNullOrWhiteSpace(StorePathOverride)
            ? Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "UserSettings", "TutorAttempts-v1.json")
            : StorePathOverride;
        private static bool ValidLearner(string value) => !string.IsNullOrWhiteSpace(value) && Regex.IsMatch(value, "^[A-Za-z0-9][A-Za-z0-9_.@-]{0,63}$");
        private static bool ValidText(string value, int max) => value != null && value.Length <= max && !value.Any(char.IsControl);
        private static bool ValidAttemptId(string value) => value != null && Regex.IsMatch(value, "^[0-9a-f]{32}$");
        private static bool ValidLesson(string value)
        {
            if(!ValidText(value, 64) || !PortableLessonPattern.IsMatch(value)) return false;
            string reason;
            return TutorSecurityPrivacy.ValidateUntrustedText(value, out reason);
        }
        private static bool ValidNote(string value)
        {
            if(!ValidText(value, MaxNote)) return false;
            string reason;
            return TutorSecurityPrivacy.ValidateUntrustedText(value, out reason);
        }
        private static bool TryParseUtc(string value, out DateTime parsed)
        {
            parsed = default(DateTime);
            if(string.IsNullOrEmpty(value)) return false;
            if(!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed)) return false;
            if(parsed.Kind != DateTimeKind.Utc) return false;
            return string.Equals(value, parsed.ToString("O", CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }
        private static DateTime UtcOrThrow(string value)
        {
            DateTime parsed;
            if(!TryParseUtc(value, out parsed)) throw new InvalidDataException("Invalid attempt timestamp in store.");
            return parsed;
        }
        private static bool ValidStore(Store s)
        {
            if(s == null || s.schema != Schema || s.items == null || s.items.Count > MaxTotal) return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach(var a in s.items)
            {
                DateTime parsedUtc;
                if(a == null || !ValidAttemptId(a.id) || !ids.Add(a.id) || !ValidLearner(a.learner) ||
                   !ValidLesson(a.lesson) || !Kinds.Contains(a.kind) || !Outcomes.Contains(a.outcome) ||
                   a.note == null || !ValidNote(a.note) || !TryParseUtc(a.timestampUtc, out parsedUtc) ||
                   a.stepIndex < 0 || a.stepIndex > MaxStep) return false;
            }
            return true;
        }
        private static bool TryReadStoreFile(string path, out Store store)
        {
            store = null;
            try
            {
                if(!File.Exists(path)) return false;
                string json = File.ReadAllText(path);
                if(string.IsNullOrWhiteSpace(json) || !Regex.IsMatch(json, "\"items\"\\s*:\\s*\\[")) return false;
                store = JsonUtility.FromJson<Store>(json);
                if(store == null || !ValidStore(store)) { store = null; return false; }
                return true;
            }
            catch
            {
                store = null;
                return false;
            }
        }
        private static Store Load()
        {
            var loaded = ProgressStore.Load<Store>(StorePath, ValidStore, false);
            // A wholly missing store is the only valid blank generation. Any
            // persisted record must carry the exact schema explicitly.
            if(loaded != null && loaded.schema == null && loaded.items != null && loaded.items.Count == 0)
                loaded.schema = Schema;
            return loaded;
        }
        private static void QuarantineCorruptPrimary(string path)
        {
            Store existing;
            if(!File.Exists(path) || TryReadStoreFile(path, out existing)) return;
            try
            {
                File.Copy(path, path + ".corrupt", true);
            }
            catch(Exception e)
            {
                throw new IOException("Cannot preserve invalid attempt history before saving; original file retained.", e);
            }
        }
        private static void Save(Store store)
        {
            if(!ValidStore(store)) throw new InvalidDataException("Invalid attempt history store.");
            string path = StorePath;
            string directory = Path.GetDirectoryName(path);
            if(!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            QuarantineCorruptPrimary(path);
            ProgressStore.Save(path, store, ValidStore);
        }
        public static Attempt Record(string learner, string lesson, int stepIndex, string kind, string outcome, string note = "", bool independent = false)
        {
            string rawLesson = lesson ?? "";
            string rawNote = note ?? "";
            if(rawLesson.Any(char.IsControl)) throw new ArgumentException("Lesson id must not contain control characters.");
            if(rawNote.Any(char.IsControl)) throw new ArgumentException("Attempt note must not contain control characters.");
            learner = (learner ?? "").Trim();
            lesson = rawLesson.Trim();
            kind = (kind ?? "").Trim().ToLowerInvariant();
            outcome = (outcome ?? "").Trim().ToLowerInvariant();
            note = rawNote.Trim();
            if(!ValidLearner(learner)) throw new ArgumentException("Learner id must be 1-64 portable characters.");
            if(!ValidText(lesson, 64) || !PortableLessonPattern.IsMatch(lesson)) throw new ArgumentException("Lesson id must be 1-64 portable characters (letters, digits, '.', '_' or '-').");
            string lessonReason;
            if(!TutorSecurityPrivacy.ValidateUntrustedText(lesson, out lessonReason)) throw new ArgumentException("Lesson id rejected: " + lessonReason);
            if(stepIndex < 0 || stepIndex > MaxStep) throw new ArgumentException("Step index must be 0-100000.");
            if(!Kinds.Contains(kind)) throw new ArgumentException("Unsupported attempt kind.");
            if(!Outcomes.Contains(outcome)) throw new ArgumentException("Unsupported attempt outcome.");
            if(!ValidText(note, MaxNote)) throw new ArgumentException("Attempt note must be <= 160 characters without control characters.");
            string reason;
            if(!TutorSecurityPrivacy.ValidateUntrustedText(note, out reason)) throw new ArgumentException("Attempt note rejected: " + reason);
            lock(Sync)
            {
                var store = Load();
                if(store.items.Count >= MaxTotal)
                {
                    var oldest = store.items.OrderBy(a => UtcOrThrow(a.timestampUtc)).ThenBy(a => a.id, StringComparer.Ordinal).First();
                    store.items.Remove(oldest);
                }
                var entry = new Attempt {id = Guid.NewGuid().ToString("N"), learner = learner, lesson = lesson, stepIndex = stepIndex,
                    kind = kind, outcome = outcome, note = note, independent = independent,
                    timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)};
                store.items.Add(entry); Save(store); return entry;
            }
        }
        public static Report Capture(string learner = "")
        {
            learner = string.IsNullOrWhiteSpace(learner) ? "default" : learner.Trim();
            if(!ValidLearner(learner)) throw new ArgumentException("Learner id must be 1-64 portable characters.");
            lock(Sync)
            {
                var all = Load().items.Where(a => string.Equals(a.learner, learner, StringComparison.Ordinal))
                    .OrderByDescending(a => UtcOrThrow(a.timestampUtc)).ThenByDescending(a => a.id, StringComparer.Ordinal).ToArray();
                var recent = all.Take(MaxRecent).ToArray();
                var allMistakes = all.Where(a => a.outcome == "failed").GroupBy(a => a.lesson + "|" + a.kind, StringComparer.Ordinal)
                    .Select(g => new Mistake {lesson = g.First().lesson, kind = g.First().kind, count = g.Count()}).ToArray();
                var mistakes = allMistakes.OrderByDescending(m => m.count).ThenBy(m => m.lesson, StringComparer.Ordinal).ThenBy(m => m.kind, StringComparer.Ordinal)
                    .Take(16).ToArray();
                var report = new Report {
                    version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture), learner = learner,
                    revision = AttemptRevision(all.OrderBy(a => UtcOrThrow(a.timestampUtc)).ThenBy(a => a.id, StringComparer.Ordinal)),
                    total = all.Length, passed = all.Count(a => a.outcome == "passed"), failed = all.Count(a => a.outcome == "failed"),
                    blocked = all.Count(a => a.outcome == "blocked"), cancelled = all.Count(a => a.outcome == "cancelled"),
                    mistakeCount = mistakes.Length, totalMistakeCount = allMistakes.Length, returnedMistakeCount = mistakes.Length,
                    returned = recent.Length, recent = recent, mistakes = mistakes,
                    limitations = new[] {
                        "Durable local candidate-attempt log only; not proof of understanding, mastery, attendance or independent work.",
                        "Failures/mistakes are grouped by lesson and kind for teaching follow-up; no automatic progress or mastery mutation occurs.",
                        "Learner identity is bound to the bridge authenticated profile (trusted clientId) or local default for untrusted/anonymous callers; spoofed student selectors are rejected.",
                        "mistakeCount and returnedMistakeCount report the at most 16 returned failure groups; totalMistakeCount reports all failed groups. Returned attempt notes stay bounded to 160 filtered characters and are present in report JSON recent entries, not compact summary items.",
                        "Bounded ring retains at most 512 attempts globally; oldest entries are evicted without external telemetry or network sync. Invalid stores are rejected and preserved/quarantined before recovery writes."
                    }
                };
                var items = new List<string> {
                    "attempts.schema=" + Schema, "attempts.version=" + report.version, "attempts.learner=" + report.learner,
                    "attempts.revision=" + report.revision,
                    "attempts.readOnly=true;bounded=true;progressMutation=false",
                    "attempts.total=" + report.total + ";passed=" + report.passed + ";failed=" + report.failed + ";blocked=" + report.blocked + ";cancelled=" + report.cancelled,
                    "attempts.returned=" + report.returned + ";mistakes=" + report.mistakeCount + ";totalMistakes=" + report.totalMistakeCount
                };
                foreach(var a in recent.Take(24)) items.Add("attempts.recent=" + a.id + ";" + a.timestampUtc + ";" + a.lesson + ";step=" + a.stepIndex + ";" + a.kind + ";" + a.outcome + ";independent=" + (a.independent ? "true" : "false"));
                foreach(var m in mistakes) items.Add("attempts.mistake=" + m.lesson + ";" + m.kind + ";count=" + m.count);
                foreach(var l in report.limitations) items.Add("attempts.limitation=" + l);
                report.items = items.Take(80).ToArray();
                return report;
            }
        }
        private static string AttemptRevision(IEnumerable<Attempt> ordered)
        {
            string text = string.Join("\n", ordered.Select(a => a.id + "|" + a.timestampUtc + "|" + a.lesson + "|" +
                a.stepIndex.ToString(CultureInfo.InvariantCulture) + "|" + a.kind + "|" + a.outcome + "|" + (a.independent ? "1" : "0")));
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
        }
        public static LessonContinuity GetLessonContinuity(string learner, string lesson)
        {
            learner = string.IsNullOrWhiteSpace(learner) ? "default" : learner.Trim();
            if(!ValidLearner(learner)) throw new ArgumentException("Learner id must be 1-64 portable characters.");
            lesson = (lesson ?? "").Trim();
            if(!ValidLesson(lesson)) throw new ArgumentException("Lesson id must be a valid portable lesson id.");
            lock(Sync)
            {
                var all = Load().items.Where(a => string.Equals(a.learner, learner, StringComparison.Ordinal) &&
                    string.Equals(a.lesson, lesson, StringComparison.Ordinal))
                    .OrderByDescending(a => UtcOrThrow(a.timestampUtc)).ThenByDescending(a => a.id, StringComparer.Ordinal).ToArray();
                var latest = all.FirstOrDefault();
                var allMistakes = all.Where(a => a.outcome == "failed").GroupBy(a => a.kind, StringComparer.Ordinal)
                    .Select(g => new Mistake {lesson = lesson, kind = g.Key, count = g.Count()})
                    .OrderByDescending(m => m.count).ThenBy(m => m.kind, StringComparer.Ordinal).ToArray();
                var mistakes = allMistakes.Take(8).ToArray();
                int independentCount = all.Count(a => a.independent);
                int independentPassed = all.Count(a => a.independent && a.outcome == "passed");
                int independentFailedOrBlocked = all.Count(a => a.independent && (a.outcome == "failed" || a.outcome == "blocked"));
                int assistedOrUnmarkedCount = all.Length - independentCount;
                int assistedOrUnmarkedPassed = all.Count(a => !a.independent && a.outcome == "passed");
                int assistedOrUnmarkedFailedOrBlocked = all.Count(a => !a.independent && (a.outcome == "failed" || a.outcome == "blocked"));
                var allFailureGroups = all.Where(a => a.outcome == "failed" || a.outcome == "blocked")
                    .GroupBy(a => a.stepIndex + "|" + a.kind, StringComparer.Ordinal)
                    .Select(g => new FailureGroup {
                        stepIndex = g.First().stepIndex, kind = g.First().kind,
                        failed = g.Count(x => x.outcome == "failed"), blocked = g.Count(x => x.outcome == "blocked"),
                        count = g.Count(), independentCount = g.Count(x => x.independent),
                        assistedOrUnmarkedCount = g.Count(x => !x.independent)
                    })
                    .OrderByDescending(g => g.count).ThenBy(g => g.stepIndex).ThenBy(g => g.kind, StringComparer.Ordinal).ToArray();
                var failureGroups = allFailureGroups.Take(8).ToArray();
                string mode = latest == null ? "fresh-start"
                    : latest.outcome == "passed" ? "continue-after-pass"
                    : latest.outcome == "cancelled" ? "restart-step" : "revisit-step";
                string guidance = latest == null
                    ? "No durable attempts for this lesson yet; start from the current lesson step and ask before any state change."
                    : latest.outcome == "passed"
                        ? "Last durable attempt passed; continue from current lesson progress without replaying prior actions blindly."
                        : latest.outcome == "cancelled"
                            ? "Last durable attempt was cancelled; restart this step from fresh observation before making changes."
                            : "Last durable attempt was " + latest.outcome + "; revisit this objective with smaller support and re-check current state instead of replaying prior edits.";
                var recent = all.Take(8).Select(a => a.outcome + ";" + a.kind + ";step=" + a.stepIndex +
                    ";independent=" + (a.independent ? "true" : "false") + ";" + a.timestampUtc).ToArray();
                var continuity = new LessonContinuity {
                    lesson = lesson,
                    revision = AttemptRevision(all.OrderBy(a => UtcOrThrow(a.timestampUtc)).ThenBy(a => a.id, StringComparer.Ordinal)),
                    hasHistory = all.Length > 0, total = all.Length, passed = all.Count(a => a.outcome == "passed"),
                    failed = all.Count(a => a.outcome == "failed"), blocked = all.Count(a => a.outcome == "blocked"),
                    cancelled = all.Count(a => a.outcome == "cancelled"),
                    lastOutcome = latest != null ? latest.outcome : "", lastKind = latest != null ? latest.kind : "",
                    lastStepIndex = latest != null ? latest.stepIndex : -1,
                    lastTimestampUtc = latest != null ? latest.timestampUtc : "", lastIndependent = latest != null && latest.independent,
                    mistakeCount = mistakes.Length, totalMistakeCount = allMistakes.Length, recent = recent, mistakes = mistakes,
                    independentCount = independentCount, assistedOrUnmarkedCount = assistedOrUnmarkedCount,
                    independentPassed = independentPassed, assistedOrUnmarkedPassed = assistedOrUnmarkedPassed,
                    independentFailedOrBlocked = independentFailedOrBlocked,
                    assistedOrUnmarkedFailedOrBlocked = assistedOrUnmarkedFailedOrBlocked,
                    failureGroupCount = failureGroups.Length, totalFailureGroupCount = allFailureGroups.Length,
                    failureGroups = failureGroups,
                    resumeMode = mode, guidance = guidance,
                    limitations = new[] {
                        "Durable local candidate-attempt summary only; attempt notes and learner identifiers are excluded and it never proves mastery.",
                        "Safe-resume guidance is advisory and never replays actions or mutates lesson progress or scene state.",
                        "Bounded to the active learner's attempts for this lesson; at most 8 recent summaries and 8 returned failure groups.",
                        "Independent attempts are separated from assisted or unmarked attempts; non-independent practice is never counted as independent evidence and neither proves mastery."
                    }
                };
                var items = new List<string> {
                    "attemptContinuity.schema=" + continuity.schema, "attemptContinuity.lesson=" + lesson,
                    "attemptContinuity.revision=" + continuity.revision,
                    "attemptContinuity.readOnly=true;bounded=true;progressMutation=false",
                    "attemptContinuity.total=" + continuity.total + ";passed=" + continuity.passed + ";failed=" + continuity.failed +
                        ";blocked=" + continuity.blocked + ";cancelled=" + continuity.cancelled,
                    "attemptContinuity.mistakes=" + continuity.mistakeCount + ";totalMistakes=" + continuity.totalMistakeCount,
                    "attemptContinuity.resume=" + continuity.resumeMode + ";hasHistory=" + (continuity.hasHistory ? "true" : "false"),
                    "attemptContinuity.independence=independent:" + independentCount + ";independentPassed:" + independentPassed +
                        ";independentFailedOrBlocked:" + independentFailedOrBlocked + ";assistedOrUnmarked:" + assistedOrUnmarkedCount +
                        ";assistedOrUnmarkedPassed:" + assistedOrUnmarkedPassed + ";assistedOrUnmarkedFailedOrBlocked:" + assistedOrUnmarkedFailedOrBlocked,
                    "attemptContinuity.failureGroups=returned:" + failureGroups.Length + ";total:" + allFailureGroups.Length,
                    "attemptContinuity.guidance=" + continuity.guidance
                };
                foreach(var m in mistakes) items.Add("attemptContinuity.mistake=" + m.kind + ";count=" + m.count);
                foreach(var g in failureGroups)
                    items.Add("attemptContinuity.failureGroup=step=" + g.stepIndex + ";kind=" + g.kind + ";failed=" + g.failed + ";blocked=" + g.blocked +
                        ";count=" + g.count + ";independent=" + g.independentCount + ";assistedOrUnmarked=" + g.assistedOrUnmarkedCount);
                foreach(var limitation in continuity.limitations) items.Add("attemptContinuity.limitation=" + limitation);
                continuity.items = items.Take(32).ToArray();
                return continuity;
            }
        }
    }
}
