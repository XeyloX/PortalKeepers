using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    // v1.41 lesson evidence model. Keeps four distinct kinds of evidence:
    // setup/scene checks, static script implementation inspection, persisted
    // Play Mode runtime verification, and learner review attestation.
    // Only setup checks are automated; source inspection is structural
    // evidence, runtime records are local runtime checks (not mastery or
    // gameplay proof by themselves), and review confirmation is an explicit
    // learner attestation, never gameplay proof. Read-only assessment never
    // mutates lesson progress.
    public static class TutorLessonEvidence
    {
        public const string Schema = "tutor-lesson-evidence-state-1";
        public const string StoreSchema = "tutor-runtime-evidence-1";
        public const string Boundary = "Setup checks, attached script inspection, Play Mode runtime checks and learner review confirmations (learner-confirmed attestations) are separate evidence; review confirmation is never gameplay proof, and none of these alone proves durable understanding.";
        public const int MaxSourceBytes = 512 * 1024, MaxChecks = 16, MaxRecords = 64, MaxField = 120, MaxMethods = 16;
        private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static readonly Regex PortableLesson = new Regex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant);
        private static readonly object Sync = new object();
        public static string StorePathOverride;
        private static readonly string[] RuntimeHooks = {"Update", "FixedUpdate", "LateUpdate", "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit", "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnControllerColliderHit", "OnGUI"};
        private static readonly string[] RuntimeWords = {
            "play mode", "playmode", "runtime", "gameplay", "play the game", "in play", "test that",
            "wasd", "moves the player", "move the player", "movement check", "jump", "pressing the key", "apply movement"
        };
        private static readonly HashSet<string> LifecycleSet = new HashSet<string>(TutorCodeAnalysis.LifecycleNames, StringComparer.Ordinal);

        [Serializable]
        public class ScriptInspection
        {
            public string path, typeName, state, summary;
            public bool found, balanced, sourceAvailable, stub, verified;
            public int methodCount, nonEmptyMethodCount;
            public string[] methods, emptyMethods, implementedMethods;
        }

        [Serializable]
        public class EvidenceCheck
        {
            public string label, kind, target, component;
            public bool passed;
        }

        [Serializable]
        public class RuntimeRecord
        {
            public string schema = StoreSchema, lesson, source, status, evaluatedUtc;
            public bool passed;
            public int checksTotal, checksPassed;
            public EvidenceCheck[] checks = Array.Empty<EvidenceCheck>();
        }

        [Serializable]
        private class Store
        {
            public string schema = StoreSchema;
            public List<RuntimeRecord> items = new List<RuntimeRecord>();
        }

        [Serializable]
        public class RuntimeReport
        {
            public string schema = StoreSchema, lesson, status, source, evaluatedUtc, summary;
            public bool readOnly = true, progressMutation = false, verified, required, hasRecord;
            public int checksPassed, checksTotal;
            public EvidenceCheck[] checks = Array.Empty<EvidenceCheck>();
            public string[] items, limitations;
        }

        [Serializable]
        public class LessonEvidence
        {
            public string schema = Schema, lesson, setupEvidence, implementationEvidence, runtimeEvidence, knowledgeEvidence, evidenceStatus, summary, boundary = Boundary;
            public bool stepsComplete, setupVerified, implementationRequired, implementationVerified, runtimeRequired, runtimeVerified;
            public bool knowledgeRequired, knowledgeAttested, pending, verified;
            public string[] missing = Array.Empty<string>();
            public ScriptInspection[] scripts = Array.Empty<ScriptInspection>();
            public RuntimeReport runtime;
            public string[] items = Array.Empty<string>();
        }

        private static string Sanitize(string raw, int max = MaxField)
        {
            if(string.IsNullOrWhiteSpace(raw)) return "";
            var chars = raw.Where(c => !char.IsControl(c)).ToArray();
            string clean = new string(chars).Trim();
            if(clean.Length > max) clean = clean.Substring(0, Math.Max(0, max - 3)) + "...";
            return clean;
        }

        private static bool ValidText(string value, int max)
        {
            if(value == null || value.Length > max || value.Any(char.IsControl)) return false;
            string reason;
            return TutorSecurityPrivacy.ValidateUntrustedText(value, out reason);
        }

        private static bool ValidTimestamp(string value)
        {
            if(string.IsNullOrEmpty(value)) return false;
            DateTime parsed;
            if(!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed)) return false;
            return parsed.Kind == DateTimeKind.Utc;
        }

        public static string StorePath
        {
            get
            {
                if(!string.IsNullOrWhiteSpace(StorePathOverride)) return StorePathOverride;
                string storage = Lessons.ActiveDeveloperStorage;
                string directory = Path.GetDirectoryName(storage) ?? Path.Combine(Root, "UserSettings");
                string profile = Path.GetFileNameWithoutExtension(storage);
                if(string.IsNullOrWhiteSpace(profile)) profile = "TutorLessons-v1";
                return Path.Combine(directory, "TutorRuntimeEvidence-" + profile + ".json");
            }
        }

        private static bool ValidRecord(RuntimeRecord r)
        {
            if(r == null || r.schema != StoreSchema || !ValidText(r.lesson, 64) || !PortableLesson.IsMatch(r.lesson) ||
               !ValidText(r.source, 32) || !ValidText(r.status, 16) || !ValidTimestamp(r.evaluatedUtc) ||
               r.checks == null || r.checks.Length > MaxChecks || r.checksTotal < 0 || r.checksTotal > 100 ||
               r.checksPassed < 0 || r.checksPassed > r.checksTotal) return false;
            foreach(var c in r.checks)
                if(c == null || !ValidText(c.label ?? "", MaxField) || !ValidText(c.kind ?? "", 64) ||
                   !ValidText(c.target ?? "", MaxField) || !ValidText(c.component ?? "", MaxField)) return false;
            return true;
        }

        private static bool ValidStore(Store s)
        {
            if(s == null || s.schema != StoreSchema || s.items == null || s.items.Count > MaxRecords) return false;
            var lessons = new HashSet<string>(StringComparer.Ordinal);
            foreach(var r in s.items)
                if(!ValidRecord(r) || !lessons.Add(r.lesson)) return false;
            return true;
        }

        private static string cachePath;
        private static long cacheTicks = -1, cacheLength = -1;
        private static Store cacheStore;

        private static Store LoadStore()
        {
            string path = StorePath;
            if(!File.Exists(path))
            {
                cacheStore = null; cachePath = path; cacheTicks = -1; cacheLength = -1;
                return new Store();
            }
            var info = new FileInfo(path);
            long ticks = info.LastWriteTimeUtc.Ticks, length = info.Length;
            if(cacheStore != null && string.Equals(cachePath, path, StringComparison.Ordinal) && ticks == cacheTicks && length == cacheLength)
                return cacheStore;
            var loaded = ProgressStore.Load<Store>(path, ValidStore, false);
            if(loaded != null && loaded.schema == null && loaded.items != null && loaded.items.Count == 0)
                loaded.schema = StoreSchema;
            if(loaded == null || !ValidStore(loaded)) throw new InvalidDataException("Invalid runtime evidence store.");
            cacheStore = loaded; cachePath = path; cacheTicks = ticks; cacheLength = length;
            return loaded;
        }

        private static void SaveStore(Store store)
        {
            if(!ValidStore(store)) throw new InvalidDataException("Invalid runtime evidence store.");
            string path = StorePath;
            string directory = Path.GetDirectoryName(path);
            if(!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            ProgressStore.Save(path, store, ValidStore);
            cacheStore = null; cacheTicks = -1; cacheLength = -1; cachePath = null;
        }

        public static RuntimeRecord RecordRuntime(string lesson, string source, string status, RuntimeChecks.Check[] checks)
        {
            string rawLesson = lesson ?? "", rawStatus = status ?? "";
            if(rawLesson.Any(char.IsControl) || rawStatus.Any(char.IsControl)) throw new ArgumentException("Runtime evidence text must not contain control characters.");
            lesson = rawLesson.Trim();
            if(!ValidText(lesson, 64) || !PortableLesson.IsMatch(lesson)) throw new ArgumentException("Lesson id must be 1-64 portable characters.");
            string reason;
            if(!TutorSecurityPrivacy.ValidateUntrustedText(lesson, out reason)) throw new ArgumentException("Lesson id rejected: " + reason);
            source = Sanitize((source ?? "runtime").Trim().ToLowerInvariant(), 32);
            if(source != "runtime.assert" && source != "verify.run") source = "runtime";
            status = Sanitize(rawStatus.Trim().ToUpperInvariant(), 16);
            if(status.Length == 0) status = "UNKNOWN";
            if(checks == null || checks.Length == 0) throw new ArgumentException("Runtime evidence requires at least one runtime check.");
            int passedCount = checks.Count(c => c != null && c.passed);
            bool passed = string.Equals(status, "OK", StringComparison.Ordinal) && passedCount == checks.Length;
            var summaries = new List<EvidenceCheck>();
            foreach(var c in checks.Where(x => x != null).Take(MaxChecks))
                summaries.Add(new EvidenceCheck {
                    label = Sanitize(c.label ?? c.detail ?? "runtime check", MaxField),
                    kind = Sanitize(c.kind ?? "", 64),
                    target = Sanitize(c.target ?? "", MaxField),
                    component = Sanitize(c.component ?? "", MaxField),
                    passed = c.passed
                });
            var record = new RuntimeRecord {
                lesson = lesson, source = source, status = status, passed = passed, checksTotal = checks.Length,
                checksPassed = passedCount, checks = summaries.ToArray(),
                evaluatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            };
            lock(Sync)
            {
                var store = LoadStore();
                store.items.RemoveAll(r => string.Equals(r.lesson, lesson, StringComparison.Ordinal));
                if(store.items.Count >= MaxRecords)
                {
                    var oldest = store.items.OrderBy(r => r.evaluatedUtc, StringComparer.Ordinal).ThenBy(r => r.lesson, StringComparer.Ordinal).First();
                    store.items.Remove(oldest);
                }
                store.items.Add(record);
                SaveStore(store);
            }
            return record;
        }

        private static string ActiveLessonId()
        {
            try
            {
                var current = Lessons.Current();
                string id = (current?.items ?? Array.Empty<string>()).FirstOrDefault(x => x.StartsWith("id=", StringComparison.Ordinal));
                if(string.IsNullOrEmpty(id)) return "";
                id = id.Substring(3);
                return string.IsNullOrEmpty(id) || id == "none" ? "" : id;
            }
            catch { return ""; }
        }

        // Called by the bridge after Play Mode runtime.assert/verify.run. Never
        // breaks the runtime response if the evidence store is unavailable.
        public static RuntimeRecord RecordRuntimeForActiveLesson(string source, string status, RuntimeChecks.Check[] checks, string requestedLesson = null)
        {
            try
            {
                if(checks == null || checks.Length == 0) return null;
                string lesson = (requestedLesson ?? "").Trim();
                if(string.IsNullOrEmpty(lesson) || lesson == "none" || !PortableLesson.IsMatch(lesson)) lesson = ActiveLessonId();
                if(string.IsNullOrEmpty(lesson)) return null;
                var pack = Lessons.FindPack(lesson);
                if(pack == null) return null;
                return RecordRuntime(lesson, source, status, checks);
            }
            catch { return null; }
        }

        public static RuntimeReport GetRuntimeReport(string lesson, bool required = true)
        {
            lesson = (lesson ?? "").Trim();
            var report = new RuntimeReport {
                lesson = lesson, required = required, status = "not-verified", summary = "Runtime/gameplay behavior not verified by a Play Mode check.",
                limitations = new[] {
                    "Runtime records come only from local Editor bridge runtime.assert/verify.run outcomes tied to the active lesson and developer profile.",
                    "A runtime record is bounded local check evidence, not proof of durable understanding or independent mastery.",
                    "Review confirmation alone is never runtime or gameplay proof."
                }
            };
            if(string.IsNullOrEmpty(lesson) || !PortableLesson.IsMatch(lesson))
            {
                report.items = new[] {"runtime.required=" + (required ? "true" : "false"), "runtime.status=not-verified", "runtime.records=0", "runtime.progressMutation=false"};
                return report;
            }
            try
            {
                var store = LoadStore();
                var record = store.items.FirstOrDefault(r => string.Equals(r.lesson, lesson, StringComparison.Ordinal));
                if(record != null)
                {
                    report.hasRecord = true; report.source = record.source; report.status = record.status;
                    report.evaluatedUtc = record.evaluatedUtc; report.checks = record.checks ?? Array.Empty<EvidenceCheck>();
                    report.checksPassed = record.checksPassed; report.checksTotal = record.checksTotal;
                    report.verified = record.passed && record.checksPassed == record.checksTotal && string.Equals(record.status, "OK", StringComparison.OrdinalIgnoreCase);
                    report.summary = report.verified ? "Play Mode runtime checks verified this lesson." : "Runtime checks did not verify this lesson; setup and review confirmations are separate evidence.";
                }
            }
            catch
            {
                report.status = "unavailable";
                report.summary = "Runtime evidence store could not be read; runtime behavior remains unverified.";
            }
            report.items = new[] {
                "runtime.required=" + (required ? "true" : "false"),
                "runtime.hasRecord=" + (report.hasRecord ? "true" : "false"),
                "runtime.status=" + report.status,
                "runtime.checks=" + report.checksPassed + "/" + report.checksTotal,
                "runtime.progressMutation=false"
            };
            return report;
        }

        public static RuntimeReport CaptureRuntime(string lesson, bool required = true) => GetRuntimeReport(lesson, required);

        public static string[] RuntimeWordsForTest => RuntimeWords.ToArray();

        // Lightweight lexical source scanner. Deliberately does not attempt a
        // full C# parser; it only answers whether the named behaviour class
        // has executable method bodies or only empty/placeholder lifecycle
        // methods, and never mutates assets.
        public static ScriptInspection InspectSource(string relativePath, string source, string typeName)
        {
            string path = Sanitize((relativePath ?? "").Replace('\\', '/'), 160);
            string wanted = (typeName ?? "").Trim();
            var result = new ScriptInspection {
                path = path, typeName = wanted, state = "not-verified", found = false, balanced = false, sourceAvailable = source != null,
                methods = Array.Empty<string>(), emptyMethods = Array.Empty<string>(), implementedMethods = Array.Empty<string>()
            };
            if(string.IsNullOrWhiteSpace(source)) { result.summary = "Script source is unavailable."; return result; }
            string sanitized = StripCommentsAndStrings(source, out bool unterminated);
            int openBrace = sanitized.Count(c => c == '{'), closeBrace = sanitized.Count(c => c == '}');
            int openParen = sanitized.Count(c => c == '('), closeParen = sanitized.Count(c => c == ')');
            result.balanced = !unterminated && openBrace == closeBrace && openParen == closeParen;
            if(!result.balanced) { result.summary = "Script delimiters are unbalanced; implementation could not be verified."; return result; }
            if(wanted.Length == 0)
            {
                var any = Regex.Match(sanitized, @"\bclass\s+([A-Za-z_]\w*)\b");
                if(any.Success) wanted = any.Groups[1].Value;
            }
            if(wanted.Length == 0) { result.summary = "No class was found in the script."; return result; }
            result.typeName = wanted;
            var cls = Regex.Match(sanitized, @"\bclass\s+" + Regex.Escape(wanted) + @"\b[^{;]*\{");
            if(!cls.Success) { result.summary = "Class " + wanted + " was not found in " + path + "."; return result; }
            result.found = true;
            int bodyOpen = cls.Index + cls.Length - 1;
            int bodyClose = FindMatchingBrace(sanitized, bodyOpen);
            if(bodyClose <= bodyOpen) { result.summary = "Class " + wanted + " body could not be bounded."; return result; }
            string body = sanitized.Substring(bodyOpen + 1, bodyClose - bodyOpen - 1);
            int[] depth = new int[body.Length];
            int d = 0;
            for(int i = 0; i < body.Length; i++)
            {
                depth[i] = d;
                if(body[i] == '{') d++;
                else if(body[i] == '}') d = Math.Max(0, d - 1);
            }
            var methodRegex = new Regex(@"(?:^|[\s;{}])(?:(?:public|private|protected|internal|static|virtual|override|sealed|async|extern|unsafe|new|partial|abstract)\s+)*(?<ret>[A-Za-z_][\w<>,\[\]\?\.]*)\s+(?<name>[A-Za-z_]\w*)\s*\((?<args>[^)]*)\)\s*(?<term>\{|=>)", RegexOptions.CultureInvariant);
            int methodCount = 0, nonEmptyCount = 0;
            var methods = new List<string>();
            var empty = new List<string>();
            var implemented = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach(Match m in methodRegex.Matches(body))
            {
                int retIndex = m.Groups["ret"].Index;
                if(retIndex < 0 || retIndex >= depth.Length || depth[retIndex] != 0) continue;
                string name = m.Groups["name"].Value;
                if(name == "if" || name == "for" || name == "foreach" || name == "while" || name == "switch" || name == "catch" || name == "using" || name == "lock") continue;
                if(!seen.Add(name)) continue;
                if(methodCount >= 64) break;
                methodCount++;
                string rawBody = "";
                bool stub;
                int termIndex = m.Groups["term"].Index;
                if(m.Groups["term"].Value == "{")
                {
                    int close = FindMatchingBrace(body, termIndex);
                    if(close > termIndex) rawBody = body.Substring(termIndex + 1, close - termIndex - 1);
                    stub = IsStubBody(rawBody);
                }
                else
                {
                    int end = FindExpressionEnd(body, m.Index + m.Length);
                    if(end > m.Index + m.Length) rawBody = body.Substring(m.Index + m.Length, end - (m.Index + m.Length));
                    string norm = Regex.Replace(rawBody ?? "", @"\s+", "").TrimEnd(';');
                    stub = norm.Length == 0 || norm == "default" || Regex.IsMatch(norm, @"^default\(.+\)$") || Regex.IsMatch(norm, @"^thrownewNotImplementedException(?:\(\))?$");
                }
                if(methods.Count < MaxMethods) methods.Add(name);
                if(stub)
                {
                    if(empty.Count < MaxMethods) empty.Add(name);
                }
                else
                {
                    nonEmptyCount++;
                    if(implemented.Count < MaxMethods) implemented.Add(name);
                }
            }
            result.methodCount = methodCount;
            result.nonEmptyMethodCount = nonEmptyCount;
            result.methods = methods.ToArray();
            result.emptyMethods = empty.ToArray();
            result.implementedMethods = implemented.ToArray();
            if(nonEmptyCount > 0)
            {
                result.state = "verified"; result.verified = true;
                result.summary = "Executable method code found in " + string.Join(", ", implemented.Take(6).ToArray()) + ".";
                if(empty.Count > 0) result.summary += " Still empty: " + string.Join(", ", empty.Take(6).ToArray()) + ".";
            }
            else if(empty.Count > 0)
            {
                result.state = "stub"; result.stub = true;
                result.summary = "Stub implementation: " + string.Join(", ", empty.Take(6).ToArray()) + " contains no executable code. Empty lifecycle methods compile but do not implement behavior.";
            }
            else
            {
                result.state = "not-verified";
                result.summary = methodCount > 0 ? "No executable method bodies were found; behavior is not verified." : "No methods were found; a data-only component may be intentional, but behavior is not verified.";
            }
            return result;
        }

        private static bool IsStubBody(string body)
        {
            string norm = Regex.Replace(body ?? "", @"\s+", "");
            if(norm.Length == 0 || norm.All(c => c == ';')) return true;
            if(norm == "return;" || norm == "return") return true;
            if(Regex.IsMatch(norm, @"^thrownewNotImplementedException(?:\(\))?;?$")) return true;
            return false;
        }

        private static string StripCommentsAndStrings(string source, out bool unterminated)
        {
            unterminated = false;
            var chars = source.ToCharArray();
            int n = chars.Length, i = 0;
            bool inLine = false, inBlock = false, inString = false, inVerbatim = false, inChar = false;
            while(i < n)
            {
                char c = chars[i];
                if(inLine)
                {
                    if(c == '\n') inLine = false;
                    else chars[i] = ' ';
                    i++; continue;
                }
                if(inBlock)
                {
                    if(c == '*' && i + 1 < n && chars[i + 1] == '/') { chars[i] = ' '; chars[i + 1] = ' '; inBlock = false; i += 2; continue; }
                    if(c != '\n' && c != '\r') chars[i] = ' ';
                    i++; continue;
                }
                if(inString || inVerbatim)
                {
                    if(inVerbatim && c == '"' && i + 1 < n && chars[i + 1] == '"') { chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                    if(!inVerbatim && c == '\\' && i + 1 < n)
                    {
                        if(chars[i] != '\n') chars[i] = ' ';
                        if(i + 1 < n && chars[i + 1] != '\n' && chars[i + 1] != '\r') chars[i + 1] = ' ';
                        i += 2; continue;
                    }
                    bool close = c == '"';
                    if(c != '\n' && c != '\r') chars[i] = ' ';
                    i++;
                    if(close) { inString = false; inVerbatim = false; }
                    continue;
                }
                if(inChar)
                {
                    if(c == '\\' && i + 1 < n) { chars[i] = ' '; if(chars[i + 1] != '\n') chars[i + 1] = ' '; i += 2; continue; }
                    bool close = c == '\'';
                    if(c != '\n' && c != '\r') chars[i] = ' ';
                    i++;
                    if(close) inChar = false;
                    continue;
                }
                if(c == '/' && i + 1 < n && chars[i + 1] == '/') { inLine = true; chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                if(c == '/' && i + 1 < n && chars[i + 1] == '*') { inBlock = true; chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                if(c == '@' && i + 1 < n && chars[i + 1] == '"') { inVerbatim = true; chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                if(c == '$' && i + 1 < n && chars[i + 1] == '"') { inString = true; chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                if(c == '"') { inString = true; chars[i] = ' '; i++; continue; }
                if(c == '\'') { inChar = true; chars[i] = ' '; i++; continue; }
                i++;
            }
            if(inBlock || inString || inVerbatim || inChar) unterminated = true;
            return new string(chars);
        }

        private static int FindMatchingBrace(string text, int open)
        {
            int depth = 0;
            for(int i = open; i < text.Length; i++)
            {
                if(text[i] == '{') depth++;
                else if(text[i] == '}' && --depth == 0) return i;
            }
            return -1;
        }

        private static int FindExpressionEnd(string text, int start)
        {
            int paren = 0, bracket = 0, brace = 0;
            for(int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if(c == '(') paren++;
                else if(c == ')') paren--;
                else if(c == '[') bracket++;
                else if(c == ']') bracket--;
                else if(c == '{') brace++;
                else if(c == '}') { if(brace == 0) return i; brace--; }
                else if(c == ';' && paren <= 0 && bracket <= 0 && brace <= 0) return i;
            }
            return text.Length;
        }

        public static ScriptInspection InspectScript(string relativePath, string typeName)
        {
            string raw = (relativePath ?? "").Trim().Replace('\\', '/');
            var empty = new ScriptInspection {
                path = Sanitize(raw, 160), typeName = (typeName ?? "").Trim(), state = "not-verified",
                methods = Array.Empty<string>(), emptyMethods = Array.Empty<string>(), implementedMethods = Array.Empty<string>()
            };
            if(string.IsNullOrEmpty(raw) || !raw.StartsWith("Assets/", StringComparison.Ordinal) || raw.Contains("..") ||
               Path.IsPathRooted(raw) || raw.IndexOf('\\') >= 0 && raw.IndexOf('/') < 0)
            {
                empty.summary = "Script path is not an Assets/ project-relative path."; return empty;
            }
            try
            {
                string full = Path.GetFullPath(Path.Combine(Root, raw));
                string rootPrefix = Root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if(!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) { empty.summary = "Script path escapes the project directory."; return empty; }
                var info = new FileInfo(full);
                if(!info.Exists) { empty.summary = "Script file was not found at " + raw + "."; return empty; }
                if(info.Length > MaxSourceBytes) { empty.summary = "Script source exceeds the bounded inspection limit."; return empty; }
                string source = File.ReadAllText(full);
                return InspectSource(raw, source, typeName);
            }
            catch(Exception e)
            {
                empty.summary = "Script source could not be read: " + Sanitize(e.GetType().Name, 40) + ".";
                return empty;
            }
        }

        private static bool RuntimeClaim(Lessons.Pack pack)
        {
            if(pack?.steps == null) return false;
            foreach(var s in pack.steps)
            {
                if(s == null) continue;
                string text = ((s.text ?? "") + " " + (s.kind ?? "")).ToLowerInvariant();
                foreach(var word in RuntimeWords) if(text.Contains(word)) return true;
            }
            return false;
        }

        public static LessonEvidence Assess(Lessons.Pack pack, Lessons.Progress progress)
        {
            var evidence = new LessonEvidence { lesson = pack?.id ?? "" };
            if(pack?.steps == null || pack.steps.Length == 0 || progress == null) return evidence;
            int total = pack.steps.Length;
            int index = Mathf.Clamp(progress.index, 0, total);
            bool stepsComplete = progress.index >= total;
            evidence.stepsComplete = stepsComplete;
            var checks = new List<Lessons.Check>();
            bool allSetup = true;
            bool anyPassed = false;
            var scripts = new List<ScriptInspection>();
            var requiredScripts = new List<string>();
            var scriptRequirements = new List<KeyValuePair<string, string>>();
            bool hasScriptStep = false, hasScriptAsset = false;
            foreach(var s in pack.steps)
            {
                if(s == null) continue;
                if(s.kind != "reviewCheckpoint")
                {
                    Lessons.Check check;
                    try { check = Lessons.Evaluate(s); }
                    catch(Exception e) { check = new Lessons.Check {passed = false, detail = e.GetType().Name + ": " + e.Message}; }
                    checks.Add(check);
                    if(check.passed) anyPassed = true; else allSetup = false;
                }
                if(s.kind == "script" || s.kind == "scriptAsset")
                {
                    if(s.kind == "script") hasScriptStep = true; else hasScriptAsset = true;
                    string path = s.kind == "script" ? (s.value ?? "") : (s.target ?? "");
                    string type = s.kind == "script" ? (s.component ?? "") : (s.value ?? "");
                    path = path.Trim();
                    if(path.Length > 0 && !scriptRequirements.Any(r => string.Equals(r.Key, path, StringComparison.OrdinalIgnoreCase) && string.Equals(r.Value, type, StringComparison.OrdinalIgnoreCase)))
                        scriptRequirements.Add(new KeyValuePair<string, string>(path, type.Trim()));
                }
            }
            evidence.setupEvidence = allSetup ? "verified" : (anyPassed ? "partial" : "needs-work");
            evidence.setupVerified = allSetup;

            bool runtimeClaim = RuntimeClaim(pack);
            evidence.implementationRequired = hasScriptStep || (hasScriptAsset && runtimeClaim);
            if(scriptRequirements.Count > 0)
            {
                foreach(var req in scriptRequirements)
                {
                    var inspection = InspectScript(req.Key, req.Value);
                    scripts.Add(inspection);
                }
            }
            evidence.scripts = scripts.ToArray();
            if(!evidence.implementationRequired)
            {
                evidence.implementationEvidence = "not-required";
                evidence.implementationVerified = true;
            }
            else
            {
                var required = scripts.Where(s => hasScriptStep ? IsScriptStepPath(pack, s.path) : true).ToArray();
                if(required.Length == 0)
                {
                    evidence.implementationEvidence = "not-verified";
                    evidence.implementationVerified = false;
                }
                else
                {
                    bool allVerified = required.All(s => s.verified);
                    bool anyStub = required.Any(s => s.stub);
                    evidence.implementationVerified = allVerified;
                    evidence.implementationEvidence = allVerified ? "verified" : anyStub ? "stub" : "not-verified";
                }
            }

            bool runtimeHookImplemented = evidence.implementationEvidence == "verified" && scripts.Any(s =>
                (s.implementedMethods ?? Array.Empty<string>()).Any(m => RuntimeHooks.Contains(m, StringComparer.Ordinal)));
            evidence.runtimeRequired = runtimeClaim || (hasScriptStep && runtimeHookImplemented);
            evidence.runtime = GetRuntimeReport(pack.id, evidence.runtimeRequired);
            if(!evidence.runtimeRequired)
            {
                evidence.runtimeEvidence = "not-required";
                evidence.runtimeVerified = true;
            }
            else
            {
                bool relevantFound = false, anyFailed = false;
                foreach(var c in evidence.runtime.checks ?? Array.Empty<EvidenceCheck>())
                {
                    if(!IsRelevantCheck(c, pack)) continue;
                    relevantFound = true;
                    if(!c.passed) anyFailed = true;
                }
                if(!evidence.runtime.hasRecord || evidence.runtime.status == "unavailable")
                {
                    evidence.runtimeEvidence = "not-verified";
                    evidence.runtime.summary = evidence.runtime.summary;
                    evidence.runtimeVerified = false;
                }
                else if(!relevantFound)
                {
                    evidence.runtimeEvidence = "not-verified";
                    evidence.runtime.summary = "Runtime check record exists but does not cover this lesson's scene targets or behaviors.";
                    evidence.runtimeVerified = false;
                }
                else if(anyFailed || !evidence.runtime.verified || !string.Equals(evidence.runtime.status, "OK", StringComparison.OrdinalIgnoreCase))
                {
                    evidence.runtimeEvidence = "needs-work";
                    evidence.runtime.summary = "Runtime check failed or did not verify this lesson's scene targets.";
                    evidence.runtimeVerified = false;
                }
                else
                {
                    evidence.runtimeEvidence = "verified";
                    evidence.runtime.summary = "Play Mode runtime check verified lesson targets.";
                    evidence.runtimeVerified = true;
                }
            }

            int reviewTotal = pack.steps.Count(s => s != null && s.kind == "reviewCheckpoint");
            int reviewBefore = pack.steps.Take(Mathf.Clamp(progress.index, 0, total)).Count(s => s != null && s.kind == "reviewCheckpoint");
            evidence.knowledgeRequired = reviewTotal > 0;
            evidence.knowledgeAttested = stepsComplete && reviewTotal > 0;
            if(reviewTotal == 0) evidence.knowledgeEvidence = "not-assessed";
            else if(stepsComplete) evidence.knowledgeEvidence = "attestation-only";
            else if(progress.index < total && pack.steps[progress.index]?.kind == "reviewCheckpoint") evidence.knowledgeEvidence = "awaiting-review";
            else if(reviewBefore > 0) evidence.knowledgeEvidence = "partial";
            else evidence.knowledgeEvidence = "not-assessed";

            var missing = new List<string>();
            if(!evidence.setupVerified) missing.Add("setup");
            if(!evidence.implementationVerified) missing.Add("implementation");
            if(!evidence.runtimeVerified) missing.Add("runtime");
            evidence.missing = missing.ToArray();
            evidence.pending = stepsComplete && missing.Count > 0;
            evidence.verified = stepsComplete && missing.Count == 0;
            evidence.evidenceStatus = evidence.verified ? "verified" : evidence.pending ? "evidence-pending" :
                (evidence.setupVerified || evidence.implementationVerified || evidence.runtimeVerified) ? "collecting" : "not-assessed";

            var summary = new List<string>();
            summary.Add(evidence.setupVerified ? "Setup checks verified." : evidence.setupEvidence == "partial" ? "Setup checks partly verified." : "Setup checks need work.");
            if(evidence.implementationRequired)
            {
                if(evidence.implementationEvidence == "verified") summary.Add("Implementation code has executable method bodies.");
                else if(evidence.implementationEvidence == "stub") summary.Add("Implementation is still a stub: empty lifecycle methods compile but do nothing.");
                else summary.Add("Implementation behavior is not verified.");
                var stubDetail = scripts.FirstOrDefault(s => s.stub) ?? scripts.FirstOrDefault(s => !s.verified);
                if(stubDetail != null && !string.IsNullOrEmpty(stubDetail.summary)) summary.Add(stubDetail.summary);
            }
            else summary.Add("No script implementation check is required for this lesson.");
            if(evidence.runtimeRequired)
            {
                if(evidence.runtimeEvidence == "verified") summary.Add("Play Mode runtime check verified for lesson targets.");
                else if(evidence.runtimeEvidence == "needs-work") summary.Add("Runtime check failed for lesson targets.");
                else summary.Add("Runtime/gameplay behavior is not verified by a Play Mode check.");
            }
            else summary.Add("No runtime/gameplay evidence is required for this lesson.");
            if(reviewTotal > 0) summary.Add(stepsComplete ? "Review confirmation is learner attestation only, not gameplay or mastery proof." : evidence.knowledgeEvidence == "awaiting-review" ? "Review is awaiting the learner's explicit confirmation; confirmation is not gameplay proof." : "Review evidence is pending.");
            else summary.Add("Understanding is not assessed by lesson progress.");
            evidence.summary = Sanitize(string.Join(" ", summary.Distinct().ToArray()), 420);

            var items = new List<string> {
                "evidence.schema=" + Schema,
                "evidence.setup=" + evidence.setupEvidence,
                "evidence.implementation=" + evidence.implementationEvidence + ";required=" + (evidence.implementationRequired ? "true" : "false"),
                "evidence.runtime=" + evidence.runtimeEvidence + ";required=" + (evidence.runtimeRequired ? "true" : "false"),
                "evidence.knowledge=" + evidence.knowledgeEvidence + ";required=" + (evidence.knowledgeRequired ? "true" : "false"),
                "evidence.stepsComplete=" + (stepsComplete ? "true" : "false") + ";pending=" + (evidence.pending ? "true" : "false") + ";missing=" + (missing.Count == 0 ? "none" : string.Join(",", missing.ToArray())),
                "evidence.sources=setup-check,static-script-inspection,persisted-runtime-record,learner-review-attestation;progressMutation=false",
                "evidence.boundary=" + Boundary
            };
            foreach(var script in scripts.Take(4))
                items.Add("evidence.script[" + script.path + "]=" + script.state + ";summary=" + Sanitize(script.summary, 200));
            evidence.items = items.Take(16).ToArray();
            return evidence;
        }

        private static bool IsScriptStepPath(Lessons.Pack pack, string path)
        {
            return pack.steps.Any(s => s != null && s.kind == "script" &&
                string.Equals((s.value ?? "").Trim(), (path ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsRelevantCheck(EvidenceCheck check, Lessons.Pack pack)
        {
            if(check == null || pack?.steps == null) return false;
            string target = (check.target ?? "").Trim();
            string component = (check.component ?? "").Trim();
            foreach(var step in pack.steps)
            {
                if(step == null) continue;
                string stepTarget = (step.target ?? "").Trim();
                if(target.Length > 0 && stepTarget.Length > 0 && !stepTarget.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) &&
                   (string.Equals(target, stepTarget, StringComparison.OrdinalIgnoreCase) ||
                    target.EndsWith("/" + stepTarget, StringComparison.OrdinalIgnoreCase) ||
                    stepTarget.EndsWith("/" + target, StringComparison.OrdinalIgnoreCase))) return true;
                if(component.Length > 0 && !string.IsNullOrWhiteSpace(step.component) &&
                   (string.Equals(component, step.component.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    component.IndexOf(step.component.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            }
            string kind = (check.kind ?? "").Trim().ToLowerInvariant();
            bool behavioural = kind == "movement" || kind == "grounded" || kind == "nav" || kind == "navigation" ||
                kind == "waiting" || kind == "measurement" || kind == "cameramovement" || kind == "jump" || kind == "speed" ||
                kind == "propertychange" || kind == "position" || kind == "rotation" || kind == "scale" || kind == "facing";
            return behavioural && (target.Length == 0 || pack.steps.Any(s => s != null && string.Equals((s.target ?? "").Trim(), target, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
