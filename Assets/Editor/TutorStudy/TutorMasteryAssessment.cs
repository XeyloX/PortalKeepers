using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    // X12 v1.23 local, read-only-first knowledge/mastery assessment. Mastery
    // requires independent evidence across kinds; checks, completion, time and
    // AI-assisted work alone never prove mastery. No accounts or network.
    public static class TutorMasteryAssessment
    {
        public const string Schema = "tutor-mastery-assessment-1";
        public const string BundleSchema = "tutor-mastery-evidence-1";
        public const int MaxItems = 384, MaxConcepts = 64, MaxEvidencePerStudent = 512, MaxImportEvidence = 512;
        public static string StorePathOverride;

        [Serializable] public class Evidence
        {
            public string id, student, concept, lesson, kind, source, note, timestampUtc;
            public bool independent, aiAssisted;
            public int score, weight;
        }
        [Serializable] private class Store
        {
            public string schema = Schema;
            public List<Evidence> items = new List<Evidence>();
        }
        [Serializable] public class ConceptView
        {
            public string concept, mastery, rationale;
            public int evidenceCount, independentCount, aiAssistedCount;
            public float retentionScore;
            public bool independentMastery, dueForReview, prerequisiteSatisfied;
            public string[] evidenceKinds, prerequisites, recommendations;
            public string lastEvidenceUtc, nextReviewUtc;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, student;
            public bool readOnly = true, bounded = true;
            public int evidenceCount, conceptCount, masteredCount, dueCount, independentCount, aiAssistedCount;
            public string[] supportedEvidenceKinds, categories, items, limitations;
            public ConceptView[] concepts;
        }
        [Serializable] public class Bundle
        {
            public string schema = BundleSchema, version, student, exportedUtc;
            public Evidence[] evidence;
        }
        [Serializable] public class LessonEvidenceSummary
        {
            public string schema = "tutor-lesson-evidence-1", lesson;
            public bool available = true, readOnly = true, bounded = true, progressMutation = false;
            public int total, independentCount, aiAssistedCount, independentLearningEvidence, independentUnderstandingEvidence;
            public int independentApplicationEvidence, independentBelowThresholdEvidence, implementationCheckEvidence;
            public int diagnosticTestEvidence, completionOrTimeEvidence, aiAssistedPracticeEvidence, reviewEvidence;
            public string[] evidenceKinds, items, limitations;
        }

        private static readonly string[] Kinds = {
            "implementation-check", "diagnostic-test", "explanation", "reconstruction", "debugging",
            "transfer", "independent-application", "ai-assisted-practice", "completion", "elapsed-time", "review"
        };
        private static readonly string[] IndependentKinds = {"explanation", "reconstruction", "debugging", "transfer", "independent-application"};
        private static readonly string[] MasteryKinds = {"explanation", "reconstruction", "debugging", "transfer", "independent-application"};
        private static readonly string[] Categories = {"implementation-evidence", "understanding-evidence", "retention-evidence", "ai-assisted-practice", "not-mastery-evidence"};
        private static readonly string[] PrereqEdges = {
            "colliders-triggers>object-basics", "object-basics>gameobjects", "input-actions>object-basics",
            "camera-control>input-actions", "movement>physics-basics", "jump>movement", "level-design>colliders-triggers"
        };

        private static string StorePath => string.IsNullOrWhiteSpace(StorePathOverride)
            ? Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "UserSettings", "TutorMastery-v1.json")
            : StorePathOverride;
        private static bool ValidId(string s) => !string.IsNullOrWhiteSpace(s) && Regex.IsMatch(s, "^[A-Za-z0-9][A-Za-z0-9_.:-]{0,63}$");
        private static bool ValidText(string s, int max, bool allowEmpty) => s != null && s.Length <= max && (allowEmpty || s.Trim().Length > 0) && !s.Any(char.IsControl) && !TutorSecurityPrivacy.IsCredentialLike(s);
        private static void CredentialCheck(string s, string label)
        {
            string lower = (s ?? "").ToLowerInvariant();
            foreach(var bad in new[] {"trust" + "key", "trust_" + "key", "pass" + "word", "secret" + "=", "token" + "=", "bear" + "er ", "api" + "key"})
                if(lower.Contains(bad)) throw new ArgumentException(label + " must not contain credential-like text.");
        }
        private static bool Valid(Store s) => s != null && s.schema == Schema && s.items != null && s.items.Count <= MaxEvidencePerStudent &&
            s.items.All(e => e != null && ValidId(e.id) && ValidId(e.student) && ValidId(e.concept) &&
                ValidText(e.lesson ?? "", 64, true) && Kinds.Contains(e.kind) && ValidText(e.source ?? "", 64, true) &&
                ValidText(e.note ?? "", 240, true) && !string.IsNullOrEmpty(e.timestampUtc) &&
                e.score >= 0 && e.score <= 100 && e.weight >= 1 && e.weight <= 5 && !(e.independent && e.aiAssisted));
        private static Store Load()
        {
            string path = StorePath;
            if(!File.Exists(path) && !File.Exists(path + ".tmp") && !File.Exists(path + ".previous")) return new Store();
            var s = ProgressStore.Load<Store>(path, Valid, false);
            return s ?? new Store();
        }
        private static void Save(Store store)
        {
            if(!Valid(store)) throw new InvalidDataException("Invalid mastery evidence store.");
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
            ProgressStore.Save(StorePath, store, Valid);
        }
        public static string[] SupportedKinds => Kinds.ToArray();
        public static string[] CategoriesList => Categories.ToArray();
        public static Evidence RecordEvidence(string student, string concept, string kind, string lesson, string source, string note,
            bool independent, bool aiAssisted, int score, int weight)
        {
            student = (student ?? "").Trim(); concept = (concept ?? "").Trim(); kind = (kind ?? "").Trim();
            lesson = (lesson ?? "").Trim(); source = (source ?? "").Trim(); note = (note ?? "").Trim();
            if(!ValidId(student)) throw new ArgumentException("Student id must be 1-64 portable characters.");
            if(!ValidId(concept)) throw new ArgumentException("Concept id must be 1-64 portable characters.");
            if(!Kinds.Contains(kind)) throw new ArgumentException("Unsupported evidence kind.");
            if(!ValidText(lesson, 64, true)) throw new ArgumentException("Lesson id is too long or invalid.");
            if(!ValidText(source, 64, true)) throw new ArgumentException("Evidence source is too long or invalid.");
            if(!ValidText(note, 240, true)) throw new ArgumentException("Evidence note must be <=240 printable characters.");
            CredentialCheck(note, "Evidence note"); CredentialCheck(source, "Evidence source");
            if(independent && aiAssisted) throw new ArgumentException("Evidence cannot be both independent and AI-assisted.");
            if((kind == "ai-assisted-practice" || kind == "completion" || kind == "elapsed-time") && independent)
                throw new ArgumentException("AI-assisted, completion and elapsed-time evidence cannot be independent.");
            if(kind == "independent-application" && !independent)
                throw new ArgumentException("Independent evidence kinds must be marked independent.");
            if(score < 0 || score > 100) throw new ArgumentException("Score must be 0-100.");
            if(weight < 1 || weight > 5) throw new ArgumentException("Weight must be 1-5.");
            var store = Load();
            if(store.items.Count >= MaxEvidencePerStudent) throw new InvalidOperationException("Mastery evidence store is bounded to 512 entries per student.");
            var e = new Evidence {
                id = Guid.NewGuid().ToString("N"), student = student, concept = concept, kind = kind,
                lesson = lesson, source = source, note = note, independent = independent, aiAssisted = aiAssisted,
                score = score, weight = weight, timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            };
            store.items.Add(e); Save(store); return e;
        }
        private static Dictionary<string, HashSet<string>> Prerequisites()
        {
            var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(var edge in PrereqEdges)
            {
                var parts = edge.Split('>');
                if(!map.TryGetValue(parts[0], out var set)) map[parts[0]] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                set.Add(parts[1]);
            }
            return map;
        }
        private static string MasteryLevel(List<Evidence> evidence, bool due, float retention)
        {
            if(!evidence.Any()) return "unproven";
            var independent = evidence.Where(e => e.independent && MasteryKinds.Contains(e.kind)).ToList();
            bool hasImplementation = evidence.Any(e => !e.aiAssisted && !IsNonMastery(e.kind));
            if(independent.Count == 0)
                return hasImplementation ? "implemented-unverified" : "emerging";
            if(due) return "needs-review";
            bool hasUnderstanding = independent.Any(e => e.kind != "independent-application");
            bool hasApplication = independent.Any(e => e.kind == "independent-application");
            float avg = (float)independent.Average(e => e.score);
            if(hasUnderstanding && hasApplication && avg >= 70f && retention >= 65f) return "retained";
            if(hasUnderstanding || hasApplication) return "practicing";
            return "emerging";
        }
        private static bool IsNonMastery(string kind) => kind == "completion" || kind == "elapsed-time" || kind == "ai-assisted-practice";
        private static string[] Recommendations(string concept, List<Evidence> evidence, bool independentMastery, bool due, string[] prereqs, Dictionary<string, bool> mastered)
        {
            var r = new List<string>();
            if(prereqs.Any(p => !mastered.TryGetValue(p, out var ok) || !ok)) r.Add("Strengthen prerequisite concept evidence first: " + string.Join(", ", prereqs.Where(p => !mastered.TryGetValue(p, out var ok) || !ok).Take(3)));
            if(!evidence.Any(e => e.independent && IndependentKinds.Contains(e.kind))) r.Add("Ask the learner to explain or reconstruct the concept independently; checks alone are implementation evidence.");
            if(!evidence.Any(e => e.independent && e.kind == "transfer")) r.Add("Add a transfer task in a different context to test understanding beyond repetition.");
            if(!evidence.Any(e => e.kind == "debugging")) r.Add("Use a debugging/reconstruction exercise to reveal reasoning gaps.");
            if(due) r.Add("Schedule spaced review now; retention is due.");
            if(evidence.Any(e => e.aiAssisted)) r.Add("Follow AI-assisted practice with independent explanation or application; assisted work is not mastery evidence.");
            if(evidence.Any(e => !e.independent && e.score < 60)) r.Add("Revisit failed diagnostics and distinguish implementation defect from concept misunderstanding.");
            if(independentMastery) r.Add("Schedule periodic retention transfer; keep evidence local and review prerequisites.");
            return r.Take(6).ToArray();
        }
        private static float Retention(List<Evidence> evidence, DateTime nowUtc)
        {
            if(!evidence.Any()) return 0f;
            float total = 0f, weight = 0f;
            foreach(var e in evidence.Where(x => x.independent && MasteryKinds.Contains(x.kind)))
            {
                float ageDays = 0f;
                if(DateTime.TryParse(e.timestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
                    ageDays = Math.Max(0f, (float)(nowUtc - at.ToUniversalTime()).TotalDays);
                float decay = Mathf.Pow(0.9f, Math.Min(ageDays / 7f, 8f));
                total += e.score * e.weight * decay; weight += e.weight * decay + 0.0001f;
            }
            return weight > 0f ? Mathf.Clamp(total / weight, 0f, 100f) : 0f;
        }
        // Read-only per-lesson evidence counts for adaptive teaching. Notes,
        // student ids and sources are never included; activity/assisted entries
        // remain separate from independent learning evidence and no mastery
        // verdict is inferred here.
        public static LessonEvidenceSummary GetLessonEvidence(string student, string lesson)
        {
            student = (student ?? "").Trim();
            lesson = (lesson ?? "").Trim();
            if(!ValidId(student)) throw new ArgumentException("Student id must be 1-64 portable characters.");
            if(!ValidText(lesson, 64, true)) throw new ArgumentException("Lesson id is too long or invalid.");
            var store = Load();
            var list = store.items.Where(e => e.student == student && e.lesson == lesson).ToList();
            var independent = list.Where(e => e.independent && MasteryKinds.Contains(e.kind)).ToList();
            var summary = new LessonEvidenceSummary {
                lesson = lesson, total = list.Count,
                independentCount = list.Count(e => e.independent), aiAssistedCount = list.Count(e => e.aiAssisted),
                independentLearningEvidence = independent.Count,
                independentUnderstandingEvidence = independent.Count(e => e.kind != "independent-application"),
                independentApplicationEvidence = independent.Count(e => e.kind == "independent-application"),
                independentBelowThresholdEvidence = independent.Count(e => e.score < 70),
                implementationCheckEvidence = list.Count(e => e.kind == "implementation-check"),
                diagnosticTestEvidence = list.Count(e => e.kind == "diagnostic-test"),
                completionOrTimeEvidence = list.Count(e => e.kind == "completion" || e.kind == "elapsed-time"),
                aiAssistedPracticeEvidence = list.Count(e => e.aiAssisted || e.kind == "ai-assisted-practice"),
                reviewEvidence = list.Count(e => e.kind == "review"),
                evidenceKinds = list.Select(e => e.kind).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                limitations = new[] {
                    "Read-only bounded per-lesson evidence counts; notes, student identifiers and evidence sources are excluded.",
                    "Implementation checks, diagnostics, completion, elapsed time and AI-assisted practice never prove mastery and are reported separately from independent evidence.",
                    "Counts are candidate evidence summaries only; they do not mutate mastery, progress or the evidence store."
                }
            };
            summary.items = new[] {
                "evidence.schema=" + summary.schema, "evidence.lesson=" + summary.lesson,
                "evidence.readOnly=true;bounded=true;progressMutation=false",
                "evidence.total=" + summary.total + ";independent=" + summary.independentCount + ";aiAssisted=" + summary.aiAssistedCount +
                    ";independentLearning=" + summary.independentLearningEvidence + ";understanding=" + summary.independentUnderstandingEvidence +
                    ";application=" + summary.independentApplicationEvidence + ";belowThreshold=" + summary.independentBelowThresholdEvidence,
                "evidence.activity=implementationChecks:" + summary.implementationCheckEvidence + ";diagnostics:" + summary.diagnosticTestEvidence +
                    ";completionOrTime:" + summary.completionOrTimeEvidence + ";assistedPractice:" + summary.aiAssistedPracticeEvidence +
                    ";review:" + summary.reviewEvidence,
                "evidence.kinds=" + string.Join(",", summary.evidenceKinds)
            };
            return summary;
        }
        public static Report Capture(string student = "")
        {
            student = (student ?? "").Trim();
            if(student.Length > 0 && !ValidId(student)) throw new ArgumentException("Student filter id is invalid.");
            var store = Load();
            var evidence = store.items.Where(e => student.Length == 0 || e.student == student).Take(MaxEvidencePerStudent).ToList();
            var conceptsSeen = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var e in evidence) conceptsSeen.Add(e.concept);
            foreach(var known in new[] {"gameobjects", "object-basics", "physics-basics", "movement", "jump", "colliders-triggers", "input-actions", "camera-control"}) conceptsSeen.Add(known);
            var prereqMap = Prerequisites();
            var now = DateTime.UtcNow;
            var views = new List<ConceptView>();
            foreach(var concept in conceptsSeen.Take(MaxConcepts))
            {
                var list = evidence.Where(e => string.Equals(e.concept, concept, StringComparison.OrdinalIgnoreCase)).ToList();
                int independentCount = list.Count(e => e.independent && MasteryKinds.Contains(e.kind));
                int aiAssistedCount = list.Count(e => e.aiAssisted);
                bool due = false;
                DateTime last = DateTime.MinValue;
                foreach(var e in list)
                    if(DateTime.TryParse(e.timestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt) && dt.ToUniversalTime() > last)
                        last = dt.ToUniversalTime();
                int independentKinds = list.Count(e => e.independent && MasteryKinds.Contains(e.kind));
                if(last > DateTime.MinValue && independentKinds > 0)
                {
                    int intervalDays = new[] {1, 3, 7, 14, 30}[Mathf.Clamp(independentKinds - 1, 0, 4)];
                    due = now >= last.AddDays(intervalDays);
                }
                float retention = Retention(list, now);
                string level = MasteryLevel(list, due, retention);
                string[] prereqs = prereqMap.TryGetValue(concept, out var pset) ? pset.OrderBy(x => x).ToArray() : Array.Empty<string>();
                var evicted = list.Where(e => !e.aiAssisted && !IsNonMastery(e.kind)).ToList();
                bool hasUnderstanding = evicted.Any(e => e.independent && IndependentKinds.Contains(e.kind) && e.kind != "independent-application");
                bool hasApplication = evicted.Any(e => e.independent && e.kind == "independent-application");
                float avgIndependent = independentCount > 0 ? (float)list.Where(e => e.independent && MasteryKinds.Contains(e.kind)).Average(e => e.score) : 0f;
                bool independentMastery = level == "retained" && hasUnderstanding && hasApplication && !due && avgIndependent >= 70f && retention >= 65f;
                bool prereqSatisfied = true;
                foreach(var p in prereqs)
                {
                    var pe = evidence.Where(e => e.concept == p).ToList();
                    if(!pe.Any(x => x.independent && MasteryKinds.Contains(x.kind) && x.score >= 70)) prereqSatisfied = false;
                }
                views.Add(new ConceptView {
                    concept = concept, mastery = level, independentMastery = independentMastery, dueForReview = due,
                    evidenceCount = list.Count, independentCount = independentCount, aiAssistedCount = aiAssistedCount,
                    retentionScore = Mathf.Round(retention * 10f) / 10f, prerequisiteSatisfied = prereqSatisfied,
                    evidenceKinds = list.Select(e => e.kind).Distinct().OrderBy(x => x).ToArray(),
                    prerequisites = prereqs, lastEvidenceUtc = last > DateTime.MinValue ? last.ToString("O", CultureInfo.InvariantCulture) : "",
                    nextReviewUtc = last > DateTime.MinValue ? last.AddDays(new[] {1,3,7,14,30}[Mathf.Clamp(independentCount - 1, 0, 4)]).ToString("O", CultureInfo.InvariantCulture) : "",
                    rationale = independentMastery ? "Independent understanding and application evidence met retention and prerequisite rules." :
                        !list.Any() ? "No evidence recorded; mastery is unproven." : !list.Any(e => e.independent && MasteryKinds.Contains(e.kind)) ?
                        "Only implementation/completion/assisted evidence exists; understanding is unverified." : due ? "Scheduled retention interval elapsed; review is due." :
                        "Independent evidence exists but does not yet cover both understanding and application at threshold."
                });
                var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach(var p in prereqs) map[p] = evidence.Any(e => e.concept == p && e.independent && MasteryKinds.Contains(e.kind) && e.score >= 70);
                views[views.Count - 1].recommendations = Recommendations(concept, list, independentMastery, due, prereqs, map);
            }
            var report = new Report {
                version = LocalBridge.Version, generatedUtc = now.ToString("O", CultureInfo.InvariantCulture),
                student = student.Length == 0 ? "all-local" : student,
                evidenceCount = evidence.Count, conceptCount = views.Count,
                masteredCount = views.Count(v => v.independentMastery),
                dueCount = views.Count(v => v.dueForReview),
                independentCount = evidence.Count(e => e.independent), aiAssistedCount = evidence.Count(e => e.aiAssisted),
                supportedEvidenceKinds = Kinds, categories = Categories, concepts = views.ToArray(),
                limitations = new[] {
                    "Local evidence ledger only; not authentication, a formal credential or externally validated mastery.",
                    "Mastery requires independent understanding plus independent application evidence at threshold; checks, completion, elapsed time and AI-assisted work alone never prove mastery.",
                    "Retention and review intervals are deterministic local policy based on recorded timestamps; wall-clock changes can affect due state.",
                    "Other developers/learners are isolated by student id; imported bundles require explicit local merge and never overwrite unrelated students."
                }
            };
            var items = new List<string> {
                "mastery.schema=" + Schema, "mastery.version=" + report.version,
                "mastery.student=" + report.student, "mastery.readOnly=true;bounded=true;progressMutation=false",
                "mastery.summary=evidence=" + report.evidenceCount + ";concepts=" + report.conceptCount + ";mastered=" + report.masteredCount + ";due=" + report.dueCount,
                "mastery.kinds=" + string.Join(",", Kinds)
            };
            foreach(var c in views)
            {
                if(items.Count >= MaxItems) break;
                items.Add("mastery.concept[" + c.concept + "]=mastery=" + c.mastery + ";independentMastery=" + c.independentMastery +
                    ";evidence=" + c.evidenceCount + ";independent=" + c.independentCount + ";aiAssisted=" + c.aiAssistedCount +
                    ";retention=" + c.retentionScore.ToString("F1", CultureInfo.InvariantCulture) + ";due=" + c.dueForReview +
                    ";prerequisites=" + string.Join(",", c.prerequisites) + ";rationale=" + c.rationale);
                for(int i = 0; i < c.recommendations.Length && items.Count < MaxItems; i++)
                    items.Add("mastery.recommendation[" + c.concept + "." + i + "]=" + c.recommendations[i]);
            }
            report.items = items.Take(MaxItems).ToArray();
            return report;
        }
        public static Bundle Export(string student)
        {
            student = (student ?? "").Trim();
            if(!ValidId(student)) throw new ArgumentException("Student id is required.");
            var store = Load();
            return new Bundle {
                version = LocalBridge.Version, student = student, exportedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                evidence = store.items.Where(e => e.student == student).Take(MaxEvidencePerStudent).ToArray()
            };
        }
        public static string ExportJson(string student) => JsonUtility.ToJson(Export(student), true);
        public static Report ImportJson(string json, bool merge)
        {
            if(string.IsNullOrWhiteSpace(json) || json.Length > 524288) throw new ArgumentException("Mastery bundle JSON must be 1-524288 characters.");
            Bundle bundle;
            try { bundle = JsonUtility.FromJson<Bundle>(json); }
            catch(Exception e) { throw new ArgumentException("Invalid mastery bundle: " + e.Message); }
            if(bundle == null || bundle.schema != BundleSchema || !ValidId(bundle.student) || bundle.evidence == null ||
               bundle.evidence.Length > MaxImportEvidence) throw new ArgumentException("Invalid mastery bundle schema/student/evidence bounds.");
            var incoming = new List<Evidence>();
            foreach(var raw in bundle.evidence)
            {
                if(raw == null || !ValidId(raw.id) || raw.student != bundle.student || !ValidId(raw.concept) ||
                   !Kinds.Contains(raw.kind) || !ValidText(raw.lesson ?? "", 64, true) || !ValidText(raw.source ?? "", 64, true) ||
                   !ValidText(raw.note ?? "", 240, true) || string.IsNullOrEmpty(raw.timestampUtc) ||
                   raw.score < 0 || raw.score > 100 || raw.weight < 1 || raw.weight > 5 || (raw.independent && raw.aiAssisted) ||
                   ((raw.kind == "ai-assisted-practice" || raw.kind == "completion" || raw.kind == "elapsed-time") && raw.independent) ||
                   (raw.kind == "independent-application" && !raw.independent))
                    throw new ArgumentException("Invalid evidence entry in mastery bundle.");
                CredentialCheck(raw.note, "Imported evidence note"); CredentialCheck(raw.source, "Imported evidence source");
                incoming.Add(new Evidence {
                    id = raw.id, student = bundle.student, concept = raw.concept, lesson = raw.lesson, kind = raw.kind,
                    source = raw.source, note = raw.note, timestampUtc = raw.timestampUtc, independent = raw.independent,
                    aiAssisted = raw.aiAssisted, score = raw.score, weight = raw.weight
                });
            }
            var store = Load();
            if(!merge) store.items.RemoveAll(e => e.student == bundle.student);
            foreach(var e in incoming)
                if(!store.items.Any(x => x.id == e.id))
                {
                    if(store.items.Count >= MaxEvidencePerStudent) throw new InvalidOperationException("Mastery evidence store limit reached.");
                    store.items.Add(e);
                }
            Save(store);
            return Capture(bundle.student);
        }
    }
}
