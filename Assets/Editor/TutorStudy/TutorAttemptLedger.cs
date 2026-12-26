using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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

        [Serializable] public class Attempt
        {
            public string id, learner, lesson, kind, outcome, note, timestampUtc;
            public int stepIndex;
            public bool independent;
        }
        [Serializable] private class Store
        {
            public string schema = Schema;
            public List<Attempt> items = new List<Attempt>();
        }
        [Serializable] public class Mistake
        {
            public string lesson, kind;
            public int count;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, learner;
            public bool readOnly = true, bounded = true, progressMutation = false;
            public int total, passed, failed, blocked, cancelled, mistakeCount, returned;
            public Attempt[] recent;
            public Mistake[] mistakes;
            public string[] items, limitations;
        }

        private static string StorePath => string.IsNullOrWhiteSpace(StorePathOverride)
            ? Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "UserSettings", "TutorAttempts-v1.json")
            : StorePathOverride;
        private static bool ValidLearner(string value) => !string.IsNullOrWhiteSpace(value) && Regex.IsMatch(value, "^[A-Za-z0-9][A-Za-z0-9_.@-]{0,63}$");
        private static bool ValidText(string value, int max) => value != null && value.Length <= max && !value.Any(char.IsControl);
        private static bool ValidStore(Store s)
        {
            if(s == null || s.schema != Schema || s.items == null || s.items.Count > MaxTotal) return false;
            foreach(var a in s.items)
            {
                if(a == null || string.IsNullOrWhiteSpace(a.id) || string.IsNullOrWhiteSpace(a.timestampUtc) ||
                   !ValidLearner(a.learner) || !ValidText(a.lesson ?? "", 64) || !Kinds.Contains(a.kind) || !Outcomes.Contains(a.outcome) ||
                   !ValidText(a.note ?? "", MaxNote) || a.stepIndex < 0 || a.stepIndex > MaxStep) return false;
            }
            return true;
        }
        private static Store Load()
        {
            try
            {
                if(File.Exists(StorePath))
                {
                    var s = ProgressStore.Load<Store>(StorePath, ValidStore, false);
                    if(s != null && ValidStore(s)) return s;
                }
            }
            catch { }
            return new Store();
        }
        private static void Save(Store store)
        {
            if(!ValidStore(store)) throw new InvalidDataException("Invalid attempt history store.");
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
            ProgressStore.Save(StorePath, store, ValidStore);
        }
        public static Attempt Record(string learner, string lesson, int stepIndex, string kind, string outcome, string note = "", bool independent = false)
        {
            learner = (learner ?? "").Trim();
            lesson = (lesson ?? "").Trim();
            kind = (kind ?? "").Trim().ToLowerInvariant();
            outcome = (outcome ?? "").Trim().ToLowerInvariant();
            note = (note ?? "").Trim();
            if(!ValidLearner(learner)) throw new ArgumentException("Learner id must be 1-64 portable characters.");
            if(!ValidText(lesson, 64)) throw new ArgumentException("Lesson id must be <= 64 characters without control characters.");
            if(stepIndex < 0 || stepIndex > MaxStep) throw new ArgumentException("Step index must be 0-100000.");
            if(!Kinds.Contains(kind)) throw new ArgumentException("Unsupported attempt kind.");
            if(!Outcomes.Contains(outcome)) throw new ArgumentException("Unsupported attempt outcome.");
            if(!ValidText(note, MaxNote)) throw new ArgumentException("Attempt note must be <= 160 characters without control characters.");
            string reason;
            if(!TutorSecurityPrivacy.ValidateUntrustedText(note, out reason)) throw new ArgumentException("Attempt note rejected: " + reason);
            var store = Load();
            if(store.items.Count >= MaxTotal)
            {
                var oldest = store.items.OrderBy(a => a.timestampUtc, StringComparer.Ordinal).ThenBy(a => a.id, StringComparer.Ordinal).First();
                store.items.Remove(oldest);
            }
            var entry = new Attempt {id = Guid.NewGuid().ToString("N"), learner = learner, lesson = lesson, stepIndex = stepIndex,
                kind = kind, outcome = outcome, note = note, independent = independent,
                timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)};
            store.items.Add(entry); Save(store); return entry;
        }
        public static Report Capture(string learner = "")
        {
            learner = string.IsNullOrWhiteSpace(learner) ? "default" : learner.Trim();
            if(!ValidLearner(learner)) throw new ArgumentException("Learner id must be 1-64 portable characters.");
            var all = Load().items.Where(a => string.Equals(a.learner, learner, StringComparison.Ordinal))
                .OrderByDescending(a => a.timestampUtc, StringComparer.Ordinal).ThenByDescending(a => a.id, StringComparer.Ordinal).ToArray();
            var recent = all.Take(MaxRecent).ToArray();
            var mistakes = all.Where(a => a.outcome == "failed").GroupBy(a => a.lesson + "|" + a.kind, StringComparer.Ordinal)
                .Select(g => new Mistake {lesson = g.First().lesson, kind = g.First().kind, count = g.Count()})
                .OrderByDescending(m => m.count).ThenBy(m => m.lesson, StringComparer.Ordinal).Take(16).ToArray();
            var report = new Report {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture), learner = learner,
                total = all.Length, passed = all.Count(a => a.outcome == "passed"), failed = all.Count(a => a.outcome == "failed"),
                blocked = all.Count(a => a.outcome == "blocked"), cancelled = all.Count(a => a.outcome == "cancelled"),
                mistakeCount = mistakes.Length, returned = recent.Length, recent = recent, mistakes = mistakes,
                limitations = new[] {
                    "Durable local candidate-attempt log only; not proof of understanding, mastery, attendance or independent work.",
                    "Failures/mistakes are grouped by lesson and kind for teaching follow-up; no automatic progress or mastery mutation occurs.",
                    "Learner profile ids are isolated by explicit learner argument; authenticated profile selection remains the caller responsibility at the bridge boundary.",
                    "Bounded ring retains at most 512 attempts globally; oldest entries are evicted without external telemetry or network sync."
                }
            };
            var items = new List<string> {
                "attempts.schema=" + Schema, "attempts.version=" + report.version, "attempts.learner=" + report.learner,
                "attempts.readOnly=true;bounded=true;progressMutation=false",
                "attempts.total=" + report.total + ";passed=" + report.passed + ";failed=" + report.failed + ";blocked=" + report.blocked + ";cancelled=" + report.cancelled,
                "attempts.returned=" + report.returned + ";mistakes=" + report.mistakeCount
            };
            foreach(var a in recent.Take(24)) items.Add("attempts.recent=" + a.id + ";" + a.timestampUtc + ";" + a.lesson + ";step=" + a.stepIndex + ";" + a.kind + ";" + a.outcome + ";independent=" + (a.independent ? "true" : "false"));
            foreach(var m in mistakes) items.Add("attempts.mistake=" + m.lesson + ";" + m.kind + ";count=" + m.count);
            foreach(var l in report.limitations) items.Add("attempts.limitation=" + l);
            report.items = items.Take(80).ToArray();
            return report;
        }
    }
}
